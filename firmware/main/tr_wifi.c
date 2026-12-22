/* Canale WiFi: stazione con le credenziali inviate dal PC, server TCP (un client alla volta, l'ultimo vince)
 * e risposta alla scoperta UDP in broadcast. */
#include <string.h>
#include "app.h"
#include "esp_app_desc.h"
#include "esp_event.h"
#include "esp_timer.h"
#include "esp_log.h"
#include "esp_mac.h"
#include "esp_netif.h"
#include "esp_wifi.h"
#include "freertos/FreeRTOS.h"
#include "freertos/semphr.h"
#include "freertos/task.h"
#include "lwip/sockets.h"

static const char *TAG = "wifi";

static volatile wifi_state_t s_state = WIFI_OFF;
static char s_ip[16];
static bool s_inited, s_started, s_servers;
static int s_retry;
static volatile int s_client = -1;
static SemaphoreHandle_t s_tx_mutex;
static esp_netif_t *s_netif;
static esp_timer_handle_t s_retry_timer;

static void retry_cb(void *arg)
{
    if (s_started && g_set.ssid[0]) esp_wifi_connect();
}

const char *wifi_tr_state_name(wifi_state_t s)
{
    static const char *n[] = {"off", "connecting", "connected", "failed"};
    return n[s];
}

wifi_state_t wifi_tr_state(void) { return s_state; }
const char *wifi_tr_ip(void) { return s_ip; }
const char *wifi_tr_ssid(void) { return g_set.ssid; }

int wifi_tr_rssi(void)
{
    wifi_ap_record_t ap;
    if (s_state == WIFI_CONNECTED && esp_wifi_sta_get_ap_info(&ap) == ESP_OK) return ap.rssi;
    return 0;
}

void wifi_tr_report(void)
{
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "net");
    cJSON_AddStringToObject(o, "wifi", wifi_tr_state_name(s_state));
    cJSON_AddStringToObject(o, "ssid", g_set.ssid);
    cJSON_AddStringToObject(o, "ip", s_ip);
    cJSON_AddNumberToObject(o, "rssi", wifi_tr_rssi());
    cJSON_AddBoolToObject(o, "ble", ble_tr_enabled());
    link_send_json(o);
}

static void notify_ui(void)
{
    if (UI_LOCK()) {
        ui_conn_changed();
        UI_UNLOCK();
    }
}

/* ---------- TCP ---------- */

int tcp_tr_write(const uint8_t *data, size_t len)
{
    int fd = s_client;
    if (fd < 0) return -1;
    xSemaphoreTake(s_tx_mutex, portMAX_DELAY);
    size_t done = 0;
    while (done < len) {
        int n = send(fd, data + done, len - done, 0);
        if (n <= 0) break;
        done += n;
    }
    xSemaphoreGive(s_tx_mutex);
    return (int)done;
}

static void client_task(void *arg)
{
    int fd = (int)(intptr_t)arg;
    uint8_t *buf = malloc(1024);
    for (;;) {
        int n = recv(fd, buf, 1024, 0);
        if (n <= 0) break;
        if (s_client != fd) break;   /* sostituito da un nuovo client */
        link_rx(TR_TCP, buf, n);
    }
    free(buf);
    if (s_client == fd) {
        s_client = -1;
        link_tr_closed(TR_TCP);
        notify_ui();
    }
    close(fd);
    ESP_LOGI(TAG, "client TCP chiuso");
    vTaskDelete(NULL);
}

static void tcp_server_task(void *arg)
{
    int ls = socket(AF_INET, SOCK_STREAM, IPPROTO_IP);
    int one = 1;
    setsockopt(ls, SOL_SOCKET, SO_REUSEADDR, &one, sizeof(one));
    struct sockaddr_in addr = {.sin_family = AF_INET, .sin_port = htons(WD_TCP_PORT), .sin_addr.s_addr = htonl(INADDR_ANY)};
    if (bind(ls, (struct sockaddr *)&addr, sizeof(addr)) != 0 || listen(ls, 2) != 0) {
        ESP_LOGE(TAG, "server TCP: errore %d", errno);
        close(ls);
        vTaskDelete(NULL);
    }
    for (;;) {
        struct sockaddr_in ca;
        socklen_t cl = sizeof(ca);
        int fd = accept(ls, (struct sockaddr *)&ca, &cl);
        if (fd < 0) continue;
        setsockopt(fd, IPPROTO_TCP, TCP_NODELAY, &one, sizeof(one));
        int ka = 1, idle = 10, intvl = 5, cnt = 3;
        setsockopt(fd, SOL_SOCKET, SO_KEEPALIVE, &ka, sizeof(ka));
        setsockopt(fd, IPPROTO_TCP, TCP_KEEPIDLE, &idle, sizeof(idle));
        setsockopt(fd, IPPROTO_TCP, TCP_KEEPINTVL, &intvl, sizeof(intvl));
        setsockopt(fd, IPPROTO_TCP, TCP_KEEPCNT, &cnt, sizeof(cnt));
        int old = s_client;
        xSemaphoreTake(s_tx_mutex, portMAX_DELAY);
        s_client = fd;
        xSemaphoreGive(s_tx_mutex);
        if (old >= 0) shutdown(old, SHUT_RDWR);
        link_tr_closed(TR_TCP);
        ESP_LOGI(TAG, "client TCP da %s", inet_ntoa(ca.sin_addr));
        xTaskCreate(client_task, "tcp_cli", 4096, (void *)(intptr_t)fd, 6, NULL);
    }
}

/* ---------- scoperta UDP ---------- */

static void udp_task(void *arg)
{
    int s = socket(AF_INET, SOCK_DGRAM, IPPROTO_IP);
    struct sockaddr_in addr = {.sin_family = AF_INET, .sin_port = htons(WD_UDP_PORT), .sin_addr.s_addr = htonl(INADDR_ANY)};
    bind(s, (struct sockaddr *)&addr, sizeof(addr));
    char buf[64];
    for (;;) {
        struct sockaddr_in from;
        socklen_t fl = sizeof(from);
        int n = recvfrom(s, buf, sizeof(buf) - 1, 0, (struct sockaddr *)&from, &fl);
        if (n <= 0) continue;
        buf[n] = 0;
        if (strncmp(buf, "WINDISPLAY?", 11) != 0) continue;
        cJSON *o = cJSON_CreateObject();
        cJSON_AddStringToObject(o, "t", "here");
        cJSON_AddStringToObject(o, "name", g_set.name);
        cJSON_AddStringToObject(o, "ip", s_ip);
        cJSON_AddNumberToObject(o, "port", WD_TCP_PORT);
        cJSON_AddStringToObject(o, "id", store_device_id());
        const esp_app_desc_t *d = esp_app_get_description();
        cJSON_AddStringToObject(o, "fw", d->version);
        char *str = cJSON_PrintUnformatted(o);
        cJSON_Delete(o);
        if (str) {
            sendto(s, str, strlen(str), 0, (struct sockaddr *)&from, fl);
            cJSON_free(str);
        }
    }
}

/* ---------- eventi WiFi ---------- */

static void on_event(void *arg, esp_event_base_t base, int32_t id, void *data)
{
    if (base == WIFI_EVENT && id == WIFI_EVENT_STA_START) {
        esp_wifi_connect();
    } else if (base == WIFI_EVENT && id == WIFI_EVENT_STA_DISCONNECTED) {
        s_ip[0] = 0;
        if (!g_set.ssid[0]) {
            s_state = WIFI_OFF;
        } else {
            s_state = s_retry < 5 ? WIFI_CONNECTING : WIFI_FAILED;
            s_retry++;
            /* dopo 5 tentativi si continua, piu' lentamente */
            esp_timer_stop(s_retry_timer);
            esp_timer_start_once(s_retry_timer, s_retry > 5 ? 10000000 : 1000000);
        }
        notify_ui();
    } else if (base == IP_EVENT && id == IP_EVENT_STA_GOT_IP) {
        ip_event_got_ip_t *ev = data;
        snprintf(s_ip, sizeof(s_ip), IPSTR, IP2STR(&ev->ip_info.ip));
        s_state = WIFI_CONNECTED;
        s_retry = 0;
        ESP_LOGI(TAG, "connesso, IP %s", s_ip);
        if (!s_servers) {
            s_servers = true;
            xTaskCreate(tcp_server_task, "tcp_srv", 3072, NULL, 5, NULL);
            xTaskCreate(udp_task, "udp_disc", 3072, NULL, 4, NULL);
        }
        notify_ui();
        wifi_tr_report();
    }
}

static void start_sta(void)
{
    if (!g_set.ssid[0]) return;
    wifi_config_t wc = {0};
    strlcpy((char *)wc.sta.ssid, g_set.ssid, sizeof(wc.sta.ssid));
    strlcpy((char *)wc.sta.password, g_set.pass, sizeof(wc.sta.password));
    wc.sta.threshold.authmode = g_set.pass[0] ? WIFI_AUTH_WPA_PSK : WIFI_AUTH_OPEN;
    wc.sta.pmf_cfg.capable = true;
    esp_wifi_set_mode(WIFI_MODE_STA);
    esp_wifi_set_config(WIFI_IF_STA, &wc);
    s_state = WIFI_CONNECTING;
    s_retry = 0;
    if (s_started) {
        esp_wifi_disconnect();
        esp_wifi_connect();
    } else {
        s_started = true;
        esp_wifi_start();
    }
    esp_wifi_set_ps(WIFI_PS_MIN_MODEM);   /* necessario con il Bluetooth attivo */
}

void wifi_tr_set_credentials(const char *ssid, const char *pass)
{
    strlcpy(g_set.ssid, ssid ? ssid : "", sizeof(g_set.ssid));
    strlcpy(g_set.pass, pass ? pass : "", sizeof(g_set.pass));
    store_save_settings();
    if (!g_set.ssid[0]) {
        if (s_started) {
            esp_wifi_stop();
            s_started = false;
        }
        s_state = WIFI_OFF;
        s_ip[0] = 0;
        notify_ui();
        wifi_tr_report();
        return;
    }
    start_sta();
    notify_ui();
    wifi_tr_report();
}

void wifi_tr_init(void)
{
    s_tx_mutex = xSemaphoreCreateMutex();
    const esp_timer_create_args_t ta = {.callback = retry_cb, .name = "wifi_retry"};
    esp_timer_create(&ta, &s_retry_timer);
    ESP_ERROR_CHECK(esp_netif_init());
    ESP_ERROR_CHECK(esp_event_loop_create_default());
    s_netif = esp_netif_create_default_wifi_sta();
    esp_netif_set_hostname(s_netif, g_set.name);
    wifi_init_config_t cfg = WIFI_INIT_CONFIG_DEFAULT();
    ESP_ERROR_CHECK(esp_wifi_init(&cfg));
    esp_wifi_set_storage(WIFI_STORAGE_RAM);
    esp_event_handler_register(WIFI_EVENT, ESP_EVENT_ANY_ID, on_event, NULL);
    esp_event_handler_register(IP_EVENT, IP_EVENT_STA_GOT_IP, on_event, NULL);
    s_inited = true;
    start_sta();
}
