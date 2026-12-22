/* WinDisplay: tastierino programmabile per Windows su WT32-SC01-PLUS */
#include "app.h"
#include "board.h"
#include "esp_log.h"
#include "esp_ota_ops.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"

static const char *TAG = "main";

/* dopo un aggiornamento l'immagine e' in prova: la si conferma dopo 15 s di funzionamento regolare */
static void ota_confirm_task(void *arg)
{
    vTaskDelay(pdMS_TO_TICKS(15000));
    esp_ota_mark_app_valid_cancel_rollback();
    uint8_t r[3];
    if (UI_LOCK()) {   /* il bus I2C del touch e' usato dal task di LVGL */
        board_touch_regs(r);
        UI_UNLOCK();
        ESP_LOGI(TAG, "touch: G_CTRL=%d TIME_ENTER_MONITOR=%d PMODE=%d", r[0], r[1], r[2]);
    }
    vTaskDelete(NULL);
}

void app_main(void)
{
    store_init();     /* NVS, impostazioni, layout, icone */
    proto_init();
    ESP_ERROR_CHECK(board_init());

    if (UI_LOCK()) {
        ui_init();
        UI_UNLOCK();
    }

    link_init();
    usb_tr_init();
    wifi_tr_init();
    ble_tr_init();

    xTaskCreate(ota_confirm_task, "ota_ok", 2048, NULL, 1, NULL);
    ESP_LOGI(TAG, "avviato: %s", g_set.name);
}
