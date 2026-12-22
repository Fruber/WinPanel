file(GLOB SRCS "*.c" "fonts/*.c")
idf_component_register(SRCS ${SRCS} INCLUDE_DIRS "." "fonts"
    REQUIRES esp_lcd esp_driver_i2c esp_driver_ledc esp_driver_gpio esp_driver_usb_serial_jtag
             esp_wifi esp_netif esp_event nvs_flash esp_partition spi_flash app_update esp_timer bt mbedtls)

# l'allocatore di LVGL e' referenziato solo dalla libreria lvgl: forza il link di lv_mem_psram.c
foreach(sym lv_mem_init lv_mem_deinit lv_malloc_core lv_realloc_core lv_free_core lv_mem_add_pool lv_mem_remove_pool lv_mem_monitor_core lv_mem_test_core)
    target_link_libraries(${COMPONENT_LIB} INTERFACE "-u ${sym}")
endforeach()
