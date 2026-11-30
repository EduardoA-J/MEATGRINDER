# Plan de cierre del multijugador

29 de noviembre de 2026. Base revisada: `88947de`. Alcance: F3, F4, F6-05/07, F7 y F9 del MASTER_CHECKLIST; E11 sigue siendo REQUIRED con dependencias externas. Este documento complementa FULL_GAME_DEVELOPMENT_PLAN, no sustituye sus IDs ni acredita validación.

## Orden de ejecución y criterios

1. **Lobby y plantillas (F3-02/05, F4-03, F7-02, F9-02).** Cupos exactos 2+2 o 4+4, lista por equipo, preparación confirmada por cada jugador, cambios validados por el host y arranque solo con plantilla completa y preparada. La selección de demonio se conserva para la siguiente aparición. Los modelos son presentación intercambiable, sin autoridad ni hitbox dentro del prefab visual. Estado: CÓDIGO CABLEADO Y COMPILADO; validación pendiente.
2. **Presentación de partida (F7-03/04/07/10, F8-07).** Reutilizar GameUi, VitalsPanel, fondos por mapa y música persistente. HUD online uGUI con munición, arma, poderes, muertes, marcador y resultados; avisos de conexión y salida limpia. Carga real con mínimo de tres segundos. El cliente escucha confirmaciones para audio, sin resolver daño. Estado: CÓDIGO CABLEADO Y COMPILADO; validación pendiente.
3. **Movimiento (F3-03/04/06).** Simular movimiento en el tick de Fusion, replicar estado necesario para restaurarlo, predecir el cuerpo propio y reconciliar mediante resimulación; no duplicar daño, pickups ni audio durante resimulación. Código predicho/restaurable cableado. Medir bajo latencia y pérdida antes de VALIDATED. Estado: PARTIALLY_IMPLEMENTED.
4. **Combate y mundo (F3-07/08/09/10, F6-05/07).** Confirmaciones únicas para bajas, inventario, poderes, botín y proyectiles; réplicas visuales sin lógica autoritativa. Compensación histórica de cápsulas por RTT conforme a D-03, máximo inicial 200 ms. Las llaves/puertas conservan autoridad del host. Estado: CÓDIGO CABLEADO; prueba real pendiente.
5. **Ciclo y fallos (F3-11/12/13, F9-03/04/05).** Resultados, intercambio de roles, revancha, abandono, errores y desconexión. No prometer migración/reconexión sin conservar identidad y estado. Resultados acumulados, retorno al lobby y limpieza de reconexión implementados. Se añaden guardas de generación en conexión/carga y descarte de callbacks de runners retirados, más avisos de desconexión. Sin validación nueva. Reconexión al puesto/migración/bots siguen pendientes. Estado: PARCIAL.
6. **Validación (F10-02, F9-06).** Compilación Unity; cuando el usuario vuelva a autorizar pruebas: 4 procesos 2v2 y 8 procesos 4v4, conexión Direct/relay, contención real, muertes simultáneas, latencia, pérdida, cambios de mapa, modelos y dos equipos físicos. Las sondas inyectadas no sustituyen playtest. La instrucción anterior de no ejecutar más pruebas se mantiene para esta pasada. Estado: PENDIENTE.
7. **Servicios competitivos (E11).** Identidad, matchmaking, resultados persistentes y servicio confiable requieren decisiones de proveedor, credenciales y despliegue. No se pueden acreditar por completar el flujo privado Host Mode. Estado: PENDIENTE de configuración externa.

## Decisiones y recursos

- El encargo confirma capacidad seleccionable 2v2 y 4v4; el host no puede iniciar con huecos.
- El usuario identifica los cuatro FBX de models como Marines. Se generaron Marine01–04 con rig Generic y clips iniciales; están enlazados al selector. La hoja marine-rig-contact-sheet.png muestra deformaciones que requieren pulido de pesos/animación.
- D-03 resuelta por delegación del usuario: rewind de cápsulas en host, RTT y máximo inicial de 200 ms. Cifras nuevas permanecen configurables y PENDIENTES de balance.
- No actualizar SDK/Unity/URP ni editar código de Photon. No hacer commit ni push sin nueva solicitud para esta implementación.
