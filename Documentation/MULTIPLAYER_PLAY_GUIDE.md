# Multijugador: acceso y selección

29 de noviembre de 2026. Guía del flujo implementado; la revisión actual compila, pero todavía no tiene validación de partida nueva. Estado y límites en PROGRESS.md.

Build Win64 generada: `grinder/Builds/MultiplayerProduct/MEATGRINDER.exe`. Conservar el ejecutable junto a MEATGRINDER_Data, UnityPlayer.dll y las demás carpetas/DLL de esa salida. La build no se ejecutó en esta pasada.

## Crear o entrar

Abrir Startup o Boot y elegir **MULTIJUGADOR**. El anfitrión selecciona Campaign, Continuous o Private Match y capacidad **2 CONTRA 2** o **4 CONTRA 4**. Campaign comienza en M01; los otros modos permiten mapa inicial. Private Match permite fuego amigo. El código de sala admite 4–24 letras, números o guiones; compartir el mismo código con los demás jugadores. Todas las instancias deben usar la misma versión y región de Photon.

El botón **REGIÓN** selecciona la región de Photon. Todos deben usar la misma junto al código; `VersusRules.DefaultRegion` fija el valor inicial (cae). El proveedor puede rechazar una región no disponible para la aplicación; el panel muestra el fallo de conexión.

La conexión usa el App ID de Fusion del asset local ignorado por Git. Nunca incluirlo en documentación ni commits. Para una build nueva usar el procedimiento existente de ProductSceneInstaller.BuildWindows con Unity 6000.5.6f1.

## Elegir plazas y personajes

Cada jugador entra **sin equipo** y elige **MARINES** o **DEMONIOS**. El host limita cada equipo a dos o cuatro plazas según la capacidad. **LIBERAR PLAZA** permite reorganizar una sala llena sin expulsar a nadie.

Marines elige uno de los cuatro modelos del usuario, sin repetir identidad dentro del mismo equipo. Demonios elige ligero o pesado; las clases pueden repetirse. Cambiar equipo, Marine o clase en el lobby cancela el estado de preparado de ese jugador. Cada participante pulsa **CONFIRMAR PREPARADO**. El anfitrión puede iniciar solo con 2+2 o 4+4 integrantes preparados. La ronda espera a que los clientes confirmen la carga del destino.

## Controles y ciclo

WASD mueve; espacio salta; Shift hace sprint; Ctrl agacha; ratón apunta/ataca; V usa melee; 1/2 seleccionan armas; R recarga. Se comienza solo con melee. Los demonios atacan con melee y no recogen armas, munición ni llaves. Tab muestra estadísticas. Escape abre la pausa propia; la partida de los demás continúa. **OPCIONES** reutiliza volumen, sensibilidad, FOV y ajustes de accesibilidad existentes.

Campaign recorre M01–M04 y después invierte roles; gana por salidas. Continuous acumula bajas en cuatro mapas. Private Match decide un mapa por bajas. Suicidio y fuego amigo no suman puntos; un equipo vacío pierde por abandono. Resultados conserva las estadísticas acumuladas. El anfitrión vuelve al lobby para preparar la revancha. Salir del host cierra la sala: todavía no hay migración ni recuperación del puesto anterior.

## Sustituir o pulir modelos

Los originales están en models y en Assets/_Project/05_ArtModels/Imported. Las selecciones usan Marine01–04 en Assets/_Project/02_ScriptableObjects/Resources/Marines y los prefabs derivados en 03_Prefabs/Players/Marines. El rig Generic y su controlador están en 05_ArtModels/Characters/Marines. Los modelos de demonio se asignan en Visual Prefab de DemonLight/DemonHeavy.

El modelo es presentación: raíz con pies en origen, Y arriba y +Z al frente. La autoridad usa la cápsula del perfil, nunca colliders ni scripts de gameplay del modelo. Los rigs automáticos actuales tienen deformaciones de ropa/articulaciones pendientes; abrir la hoja marine-rig-contact-sheet.png y pulir pesos y clips antes de aprobar el arte. El instalador MarineRigInstaller puede regenerar los derivados y sobrescribe sus mallas/prefabs; no ejecutarlo sobre trabajo de pesos pintados sin conservar una copia.

## Fallos de sesión y ambientación (revisión posterior a e7d3ae1)

Se muestran errores de conexión y pérdida del host. Una partida cerrada no recupera automáticamente el puesto: volver a crear/unir sala y preparar plantilla. Las tareas de una sesión vieja se cancelan o descartan antes de afectar otra. Migración de host y reconexión con recuperación siguen pendientes, sin pruebas nuevas de esta revisión.

La ambientación URP nueva vive en las escenas y es común a práctica/online. El executable anterior no se reconstruyó; abrir el proyecto Unity para ver los cambios actuales. INDUSTRIAL_ATMOSPHERE documenta perfiles, niebla y límites.
