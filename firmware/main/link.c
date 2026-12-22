/* Link: ricompone le righe JSON che arrivano da USB, TCP e BLE, le passa al protocollo e invia le risposte
 * ai canali con una sessione attiva (un canale e' attivo se ha ricevuto qualcosa negli ultimi 20 s:
 * il PC invia un ping ogni 5 s). */
#include <stdarg.h>
#include <stdio.h>
#include <string.h>
#include "app.h"
#include "esp_heap_caps.h"
#include "esp_log.h"
#include "esp_timer.h"
#include "freertos/FreeRTOS.h"
#include "freertos/queue.h"
#include "freertos/task.h"

#define ACTIVE_MS 20000

typedef struct {
    uint8_t tr;
    char *line;
} rx_item_t;

typedef struct {
    uint8_t mask;
    size_t len;
    char *data;
} tx_item_t;

static char *s_buf[TR_COUNT];
static size_t s_len[TR_COUNT];
static bool s_overflow[TR_COUNT];
static volatile int64_t s_last_rx[TR_COUNT];
static QueueHandle_t s_rxq, s_txq;
static TaskHandle_t s_tx_task, s_rx_task;
static vprintf_like_t s_orig_vprintf;

static const char *TR_NAMES[TR_COUNT] = {"usb", "wifi", "ble"};

const char *link_tr_name(tr_id_t tr) { return tr < TR_COUNT ? TR_NAMES[tr] : "?"; }

static int64_t now_ms(void) { return esp_timer_get_time() / 1000; }

bool link_active(tr_id_t tr)
{
    int64_t t = s_last_rx[tr];
    return t > 0 && now_ms() - t < ACTIVE_MS;
}

void link_tr_closed(tr_id_t tr)
{
    s_last_rx[tr] = 0;
    s_len[tr] = 0;
    s_overflow[tr] = false;
}

void link_rx(tr_id_t tr, const uint8_t *data, size_t len)
{
    char *buf = s_buf[tr];
    for (size_t i = 0; i < len; i++) {
        char c = (char)data[i];
        if (c == '\n') {
            if (!s_overflow[tr] && s_len[tr] > 0) {
                if (buf[s_len[tr] - 1] == '\r') s_len[tr]--;
                if (s_len[tr] > 0 && buf[0] == '{') {
                    char *line = heap_caps_malloc(s_len[tr] + 1, MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
                    if (!line) line = malloc(s_len[tr] + 1);
                    if (line) {
                        memcpy(line, buf, s_len[tr]);
                        line[s_len[tr]] = 0;
                        rx_item_t it = {.tr = tr, .line = line};
                        s_last_rx[tr] = now_ms();
                        if (xQueueSend(s_rxq, &it, pdMS_TO_TICKS(1000)) != pdTRUE) free(line);
                    }
                }
            }
            s_len[tr] = 0;
            s_overflow[tr] = false;
        } else if (s_len[tr] < WD_MAX_LINE - 1) {
            buf[s_len[tr]++] = c;
        } else {
            s_overflow[tr] = true;
        }
    }
}

static void enqueue(uint8_t mask, const char *line)
{
    if (!mask || !s_txq) return;
    size_t n = strlen(line);
    char *d = heap_caps_malloc(n + 2, MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
    if (!d) return;
    memcpy(d, line, n);
    d[n] = '\n';
    d[n + 1] = 0;
    tx_item_t it = {.mask = mask, .len = n + 1, .data = d};
    if (xQueueSend(s_txq, &it, pdMS_TO_TICKS(200)) != pdTRUE) free(d);
}

void link_send(const char *line)
{
    uint8_t mask = 0;
    for (int i = 0; i < TR_COUNT; i++)
        if (link_active(i)) mask |= 1 << i;
    enqueue(mask, line);
}

void link_send_to(tr_id_t tr, const char *line) { enqueue(1 << tr, line); }

void link_send_json(cJSON *obj)
{
    char *s = cJSON_PrintUnformatted(obj);
    cJSON_Delete(obj);
    if (s) {
        link_send(s);
        cJSON_free(s);
    }
}

void link_send_json_to(tr_id_t tr, cJSON *obj)
{
    char *s = cJSON_PrintUnformatted(obj);
    cJSON_Delete(obj);
    if (s) {
        link_send_to(tr, s);
        cJSON_free(s);
    }
}

static void tx_task(void *arg)
{
    tx_item_t it;
    for (;;) {
        if (xQueueReceive(s_txq, &it, portMAX_DELAY) != pdTRUE) continue;
        if (it.mask & (1 << TR_USB)) usb_tr_write((const uint8_t *)it.data, it.len);
        if (it.mask & (1 << TR_TCP)) tcp_tr_write((const uint8_t *)it.data, it.len);
        if (it.mask & (1 << TR_BLE)) ble_tr_write((const uint8_t *)it.data, it.len);
        free(it.data);
    }
}

static void rx_task(void *arg)
{
    rx_item_t it;
    for (;;) {
        if (xQueueReceive(s_rxq, &it, portMAX_DELAY) != pdTRUE) continue;
        proto_handle(it.tr, it.line);
        free(it.line);
    }
}

/* i log del firmware vanno sulla UART e, se un PC e' collegato, anche come messaggi "log" */
static int log_vprintf(const char *fmt, va_list ap)
{
    va_list ap2;
    va_copy(ap2, ap);
    int r = s_orig_vprintf ? s_orig_vprintf(fmt, ap) : vprintf(fmt, ap);
    TaskHandle_t me = xTaskGetCurrentTaskHandle();
    bool any = link_active(TR_USB) || link_active(TR_TCP) || link_active(TR_BLE);
    if (any && me != s_tx_task && s_txq && uxQueueSpacesAvailable(s_txq) > 8) {
        char msg[200];
        vsnprintf(msg, sizeof(msg), fmt, ap2);
        /* il driver WiFi scrive una riga in piu' pezzi: si scartano quelli vuoti */
        bool blank = true;
        for (const char *q = msg; *q; q++)
            if (*q != ' ' && *q != '\n' && *q != '\r') { blank = false; break; }
        if (blank) { va_end(ap2); return r; }
        char out[300];
        size_t o = 0;
        o += snprintf(out, sizeof(out), "{\"t\":\"log\",\"m\":\"");
        for (const char *p = msg; *p && o < sizeof(out) - 8; p++) {
            unsigned char c = (unsigned char)*p;
            if (c == '\n' || c == '\r') continue;
            if (c == '\x1b') {   /* salta i codici colore ANSI */
                while (*p && *p != 'm') p++;
                if (!*p) break;
                continue;
            }
            if (c == '"' || c == '\\') out[o++] = '\\';
            if (c < 0x20) c = ' ';
            out[o++] = (char)c;
        }
        o += snprintf(out + o, sizeof(out) - o, "\"}");
        link_send(out);
    }
    va_end(ap2);
    return r;
}

void link_init(void)
{
    for (int i = 0; i < TR_COUNT; i++) {
        s_buf[i] = heap_caps_malloc(WD_MAX_LINE, MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
        assert(s_buf[i]);
    }
    s_rxq = xQueueCreate(24, sizeof(rx_item_t));
    s_txq = xQueueCreate(48, sizeof(tx_item_t));
    /* gli stack restano in RAM interna: il protocollo scrive su flash e NVS */
    xTaskCreate(rx_task, "link_rx", 8192, NULL, 4, &s_rx_task);
    xTaskCreate(tx_task, "link_tx", 4096, NULL, 5, &s_tx_task);
    s_orig_vprintf = esp_log_set_vprintf(log_vprintf);
    esp_log_level_set("wifi", ESP_LOG_WARN);   /* i messaggi informativi del driver sono troppi */
}
