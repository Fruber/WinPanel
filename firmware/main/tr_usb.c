/* Canale USB: la periferica USB-Serial-JTAG dell'ESP32-S3 (la porta COM con cui si programma la scheda) */
#include "app.h"
#include "driver/usb_serial_jtag.h"
#include "esp_log.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"

static const char *TAG = "usb";
static bool s_ok;

int usb_tr_write(const uint8_t *data, size_t len)
{
    if (!s_ok || !usb_serial_jtag_is_connected()) return -1;
    size_t done = 0;
    while (done < len) {
        /* a pezzi: un blocco piu' grande del buffer di trasmissione (4096) verrebbe rifiutato intero */
        size_t part = len - done < 1024 ? len - done : 1024;
        int n = usb_serial_jtag_write_bytes(data + done, part, pdMS_TO_TICKS(100));
        if (n <= 0) return -1;   /* il PC non legge: si scarta */
        done += n;
    }
    return (int)done;
}

static void usb_rx_task(void *arg)
{
    uint8_t *buf = malloc(512);
    for (;;) {
        int n = usb_serial_jtag_read_bytes(buf, 512, pdMS_TO_TICKS(50));
        if (n > 0) link_rx(TR_USB, buf, n);
    }
}

void usb_tr_init(void)
{
    usb_serial_jtag_driver_config_t cfg = {.rx_buffer_size = 4096, .tx_buffer_size = 4096};
    esp_err_t err = usb_serial_jtag_driver_install(&cfg);
    if (err != ESP_OK) {
        ESP_LOGE(TAG, "driver: %s", esp_err_to_name(err));
        return;
    }
    s_ok = true;
    xTaskCreate(usb_rx_task, "usb_rx", 3072, NULL, 6, NULL);
}
