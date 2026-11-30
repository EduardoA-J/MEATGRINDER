# Ambientación industrial aditiva — 29 noviembre 2026

Encargo: ampliar el arte existente con las cinco imágenes de referencia aportadas por el usuario. Son referencia visual; no se extrajeron texturas ni assets de ellas. No se ejecutó MapAuthor ni ProductSceneInstaller.Install; se conservan las piezas, spawns, llaves, puertas y contenidos previos.

## Dirección por mapa

- M01: planta industrial, concreto gris, acero oxidado, retícula, andamios y luz rasante. Tanques y estructura original conservados.
- M02: castillo húmedo; concreto desgastado, parches orgánicos de musgo, niebla gris verdosa y contraste entre patios/cañones. Geometría gótica existente conservada.
- M03: templo/ruinas áridas, encofrado de tono mineral seco, contraluz ámbar; cero musgo en materiales nuevos.
- M04: islas y puentes sobre el vacío, monolitos periféricos, grises y bruma clara. No se añade suelo continuo.

## Implementación y edición

`01_Scripts/Editor/IndustrialAtmosphereInstaller.cs` ofrece **Meatgrinder → Art → Add industrial atmosphere to existing maps**. Rechaza escenas sucias/Play Mode. Añade el grupo IndustrialAtmosphere, conserva assets ya autorados y reutiliza su grupo al repetir. Las nuevas piezas periféricas no tienen collider. Los decks GratedRoute se apoyan en rutas existentes y conservan el suelo anterior; no acreditan rutas nuevas recorridas. El prefabricado reutilizable es ScaffoldDeck. El enlazado automático solo crea un puente si encuentra superficies elevadas cercanas y una línea libre; puede no crear ninguno.

Recursos: `Assets/_Project/05_ArtModels/Environment/IndustrialAtmosphere/`. Cinco superficies: FormworkConcrete, DampConcrete, AridFormwork, OxidizedSteel y SteelGrating. Texturas periódicas originales 256² de albedo sRGB, normal RGB lineal y máscara lineal (R metallic, G AO, B smoothness, A height). El shader WorldTriplanar usa metros de mundo y mezcla por normales/altura. La altura modula la mezcla, no desplaza mallas ni cambia colisiones. Las rejillas usan relieve y modulación de albedo; no son agujeros reales. El musgo es mezcla procedural con máscara espacial irregular, no vegetación instanciada.

`02_ScriptableObjects/Presentation/Atmosphere/M01…04.asset` controla color, altura, densidad, variación temporal, periodo y VolumetricMist. Desactivar VolumetricMist elimina las cajas de raymarch; conserva niebla de distancia y postprocesado. Densidad/extinción de cada caja en sus materiales M0x_Mist0/1. Todos son valores artísticos provisionales, pendientes de aprobación visual y perfilado.

MapAtmosphere aplica cambios cosméticos a la cámara local y a la cámara persistente online. No tiene autoridad ni replica clima; no altera daño, input, música, menús o fondos. Activa profundidad y postprocesado en cámaras de juego. Cada mapa tiene Volume global (ACES, Bloom, ColorAdjustments, Vignette) y Volume local DarkCanyon con transición de 12 m. Las zonas de bruma baja/altura usan shader acotado, 12 pasos, deriva temporal, extinción, profundidad opaca y suavizado de bordes. La niebla base cambia suavemente con altura y tiempo.

Reflejos: probe Custom con cubemap ambiental procedural de baja resolución y PBR dependiente de rugosidad; no captura geometría ni ofrece SSR/GI dinámica. Se conservan luces existentes y se ajustan sol rasante, sombras y relleno ambiental. Sin luces nuevas de coste ilimitado.

## URP frente a HDRP/RTX

Se usa el fallback URP expresamente permitido; Unity/URP/Fusion y paquetes conservan versiones. No hay RTX, RTAO, ray traced reflections ni ray traced GI. La niebla propia no equivale al sistema volumétrico integrado de HDRP: no incluye sombras volumétricas ni multiple scattering, y la profundidad opaca no ordena correctamente todas las transparencias. La AO está en máscaras de material; no se ha añadido RTAO/SSAO. Referencia oficial: [comparación de pipelines Unity](https://docs.unity.com/en-us/engine/6000.0/manual/render-pipelines/choose-a-render-pipeline/feature-comparison).

Una migración futura HDRP exige una tarea independiente para convertir shaders, renderer, volúmenes, materiales y perfiles de hardware. No se presenta el resultado actual como equivalencia visual final a las referencias RTX.

## Evidencia y límites

Autoría Unity: `grinder/Logs/industrial-atmosphere-authoring-final.log`. Captura con dispositivo gráfico y revisión de mensajes de shaders: `grinder/Logs/industrial-atmosphere-final-render.log`. Capturas: [M01](visual-review/industrial-atmosphere/M01.png), [M02](visual-review/industrial-atmosphere/M02.png), [M03](visual-review/industrial-atmosphere/M03.png), [M04](visual-review/industrial-atmosphere/M04.png). Son renders del Editor, no partidas ni pruebas de red. Compilación/render no miden FPS y no elevan tareas a VALIDATED. La inspección de serialización frente a HEAD está en [preservation.json](visual-review/industrial-atmosphere/preservation.json): ningún ID previo eliminado, ningún MeshFilter/collider previo cambiado y ninguna posición/escala previa movida en M01–M04; Greybox queda intacto. Se ajustan materiales, luces, cámaras y nuevos objetos. Esto no acredita ausencia de efectos en gameplay. Pendientes: lectura de enemigos durante combate, recorrido de decks, matriz de transparencias, coste GPU, calidad por hardware y pulido visual a escala de jugador.

Los PNG se exportan desde render HDR lineal con conversión a gamma. Utilidad: Meatgrinder → Art → Capture authored atmosphere. No guarda cámaras de captura en escenas. No se ejecutaron suites, nuevos procesos de jugadores ni build Windows en esta pasada; el ejecutable previo no contiene estos cambios.
