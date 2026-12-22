#pragma once
#include "esp_err.h"
#include "lvgl.h"

/* WT32-SC01-PLUS (ESP32-S3): display ST7796 i80 8-bit, touch FT5x06 I2C, LVGL via esp_lvgl_port.
 * Configurazione presa dal progetto SvegliaEsp, sulla stessa scheda. */
#define BOARD_LCD_H_RES 480
#define BOARD_LCD_V_RES 320

#define BOARD_PIN_LCD_WR   47
#define BOARD_PIN_LCD_DC   0
#define BOARD_PIN_LCD_RST  4
#define BOARD_PIN_LCD_BL   45
#define BOARD_PIN_TP_SDA   6
#define BOARD_PIN_TP_SCL   5

esp_err_t board_init(void);
void board_set_backlight(uint8_t percent);
lv_display_t *board_display(void);
void board_touch_regs(uint8_t out[3]);
