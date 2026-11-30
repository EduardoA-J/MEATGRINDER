# Auditoría técnica

**Documento histórico del 2 nov.** Sus observaciones de paquetes, scripts o integración ausentes pertenecen a esa fecha. Contexto actual: PROJECT_CONTEXT, MASTER_CHECKLIST e IMPLEMENTATION_STATUS_AUDIT; no usar este inventario para decidir qué volver a construir.

Fecha: 2 de noviembre de 2026.
Alcance: inspección de disco. No se modificó el proyecto Unity, no se instaló ni se quitó ningún paquete, skill o plugin, y no se ejecutó el Editor.

## Entorno

| Hecho | Valor observado |
|---|---|
| Editor declarado | `6000.5.6f1` (`0e0577a1a2ac`) en `grinder/ProjectSettings/ProjectVersion.txt` |
| Editor que abrió el proyecto | `F:\Unity\Hub\Editor\6000.5.6f1\Editor\Unity.exe`, revisión `0e0577a1a2ac`. Verificado en `Editor.log` el 3 de noviembre de 2026 |
| Otro Hub en Program Files | Sigue teniendo solo `2020.3.48f1` y `2020.3.49f1`. No fue el editor que abrió `grinder/` |
| CLI `unity` | Sigue sin estar en el PATH. El Editor gráfico sí está abierto |
| `grinder/Library` y `grinder/Logs` | Existen. El primer import terminó |
| Compilación | `Tundra build success`. Cero `error CS`. UPM respondió 200. Hay tres warnings de versión mínima, listados en F0-03 |
| Producto | `productName: grinder`, `companyName: DefaultCompany`, `bundleVersion: 0.1.0` |
| Color | Lineal (`m_ActiveColorSpace: 1`) |
| Pipeline | URP `com.unity.render-pipelines.universal` 17.5.0. Asset activo: `PC_RPAsset` (guid `4b83569d67af61e458304325a23e5dfd`). Renderer universal (`m_RendererType: 1`), SRP Batcher activo, sombras de luz principal a 2048 |
| Calidad | Índice actual 1 = PC. Standalone también usa PC. Android e iPhone usan Mobile. vSync 0. MSAA del asset PC: 1 |
| Input | `activeInputHandler: 1` (solo Input System). Paquete 1.20.0. Asset `Assets/InputSystem_Actions.inputactions` con mapa Player: Move, Look, Attack, Interact, Crouch, Jump, Previous, Next, Sprint |
| Scripting | `apiCompatibilityLevel: 6`. El log del editor 6.5.6 carga `BCLExtensions/runtime/netstandard2.1`. `allowUnsafeCode: 0`. Incremental GC activo. Backend explícito solo para Android (IL2CPP = 1) |
| Física | Gravedad PhysX `{0, -9.81, 0}`, solver iterations 6, queries hit triggers |
| Escena en build | Solo `Assets/Scenes/SampleScene.unity` |
| Contenido de SampleScene | Main Camera, Directional Light, Global Volume. `m_NavMeshData` nulo |
| Scripts | `Readme.cs` y `ReadmeEditor.cs` de la plantilla. Cero scripts de juego |
| Prefabs, modelos, animaciones, materiales de juego | No hay |
| Photon / Fusion | No aparece en `manifest.json` ni en `packages-lock.json`. El 3 de noviembre de 2026 se contrastó con la documentación oficial y no se instaló. Ver `DECISIONS.md`, sección «Verificación de Fusion» |
| Git | Rama `main` alineada con `origin/main`. El GDD `MEATGRINDER_GDD_TDD.docx` está versionado. No hay política de ramas escrita |
| Nube Unity | `cloudEnabled: 0`. Hay `cloudProjectId` y `organizationId` en ProjectSettings |

## Paquetes directos del manifiesto

| Paquete | Versión | Relación con el GDD |
|---|---|---|
| `com.unity.render-pipelines.universal` | 17.5.0 | Pedido |
| `com.unity.inputsystem` | 1.20.0 | Pedido |
| `com.unity.ugui` | 2.5.0 | Útil para HUD. El framework no está decidido (D-09) |
| `com.unity.test-framework` | 1.7.0 | Útil para las pruebas de la sección 21 |
| `com.unity.timeline` | 1.8.12 | No lo pide el GDD |
| `com.unity.visualscripting` | 1.9.11 | No lo pide el GDD |
| `com.unity.ai.navigation` | 2.0.14 | Los monstruos son jugadores. No hay NavMesh |
| `com.unity.multiplayer.center` | 1.0.1 | Hub de multiplayer de Unity. No es Photon |
| `com.unity.collab-proxy` | 2.13.3 | Versionado de Unity. El repo usa Git |
| `com.unity.ide.rider` / `visualstudio` | 3.0.38 / 2.0.26 | IDEs |
| Módulos `com.unity.modules.*` | 1.0.0 | Plantilla |

Transitivos relevantes: `com.unity.render-pipelines.core` 17.5.0, `com.unity.shadergraph` 17.5.0, `com.unity.burst` 1.8.29, `com.unity.collections` 6.5.0, `com.unity.mathematics` (dependencia de Burst).

El 3 de noviembre de 2026 `upm.log` cerró `project:resolve-packages` con HTTP 200. Fusion no es una entrada de UPM: vive en `Assets/Photon`. La importación añadió `com.unity.nuget.mono-cecil` como dependencia directa en la versión ya resuelta, 1.11.6. URP sigue en 17.5.0.

## Diferencias entre código y GDD

| GDD | Repositorio |
|---|---|
| `Assets/_Project/` con escenas Boot, Menus y Maps | `Assets/Scenes/SampleScene.unity` y `Assets/Settings/` |
| Fusion 2, sesión, autoridad | SDK 2.1.4 y sonda Host/Client en `NetworkTest`. App ID local, fuera de git. Sin movimiento, daño ni mapa de juego |
| Controlador, armas, salud, monstruos | Ausentes |
| Nombre de producto MEATGRINDER | `grinder` |
| Gravedad de movimiento configurable | Solo la gravedad por defecto de PhysX |
| Input de FPS de arena | Asset de plantilla, con Crouch y Sprint |

## Skills, plugins y herramientas

Criterio: una skill instalada es un paquete de instrucciones. Se considera ejecutable solo si esta sesión puede leerla y si la herramienta que necesita está presente. El 3 de noviembre de 2026 David pidió borrar del repositorio las skills que no aplican a este juego. Esas carpetas ya no están en `.cursor/skills`.

Ubicación de las skills de Unity y del orquestador: `f:\MAPAUNI\MEATGRINDER\.cursor\skills\<nombre>\SKILL.md`.
Skills de producto Cursor: `C:\Users\pc\.cursor\skills-cursor\`.
Skills de Codex: `C:\Users\pc\.agents\skills\`.
Plugins de Cursor en caché: Miro, Trello, Figma y Prisma. En esta sesión hay MCP de Miro, Trello y Figma, más las herramientas nativas de Cursor. No hay MCP de Unity.

### Tabla

| Herramienta | Función | Compatibilidad | Utilidad | Justificación |
|---|---|---|---|---|
| `unity-cli` | Conducir el Editor, builds, tests y el MCP de Unity | Instrucciones de Unity 6. El binario no está instalado y falta `com.unity.pipeline` | ÚTIL | Sirve cuando existan el editor 6.5.6 y el CLI. Hoy no ejecuta nada |
| `unity-package-management` | Añadir y comprobar paquetes UPM | Compatible con el manifiesto actual | ÚTIL | Sirve para paquetes del registro. Fusion ya entró como `.unitypackage` |
| `physics-3d-collision` | Diagnosticar colisiones PhysX 3D | Compatible con Unity 6. Pide editar sin preguntar | ÚTIL | El juego es 3D. La regla de flujo limita las ediciones al alcance aprobado |
| `ui` | Elegir uGUI, UI Toolkit o IMGUI | Compatible | ÚTIL | El GDD no fija framework. Esta skill evita mezclarlos |
| `ui-ugui` | Canvas, RectTransform, prefabs de UI | Compatible. uGUI 2.5.0 instalado | ÚTIL | HUD y menús propuestos en D-09 |
| `ui-uitk` | UXML y USS | Compatible con el módulo UIElements | ÚTIL | Reservada a herramientas de editor |
| `ui-imgui` | Inspectores y ventanas IMGUI | Compatible | ÚTIL | Solo si se mantiene código IMGUI. El proyecto nuevo de editor debería ir a UI Toolkit |
| `urp-postprocessing` | Volumes: bloom, color, viñeta | URP 17 ya está | ÚTIL | Fase de look. Hay `DefaultVolumeProfile` y `SampleSceneProfile` |
| `validate-urp-render-graph-renderer-feature` | Revisar un Renderer Feature de Unity 6 | Compatible con URP 17 | ÚTIL | Solo cuando exista un feature propio. Hoy no hay |
| `shader-graph-create-custom-node` | Nodos HLSL para Shader Graph | Shader Graph 17.5.0 está como transitivo | ÚTIL | Fase de materiales. No hace falta para el MVP |
| `audio-setup-mixers` | Enrutar fuentes a grupos de mixer | Compatible. No hay mixer en el proyecto | ÚTIL | La mezcla está pedida en la sección 17 |
| `optimize-audio` | Memoria, load type, mono | Compatible | ÚTIL | Fase 8 y 10, cuando haya clips |
| `optimize-text-mesh-pro` | Fuentes TMP y atlases | TMP llega con uGUI 2 | ÚTIL | HUD. No hay fuente de juego todavía |
| `generate-editor-search-query` | Búsquedas dentro del Editor | Requiere Editor abierto | ÚTIL | Cuando 6.5.6 esté abierto |
| `game-team-orchestrator` | Coordinar varios especialistas de GameForge | El archivo se lee. `disable-model-invocation: true`. Invoca skills y docs que no están | ÚTIL | Referencia de handoffs. No es un equipo ejecutable |
| `initialize-ai-navigation` | NavMesh, agentes, patrullas | El paquete 2.0.14 está. El GDD no pide IA | NO APLICABLE | Los monstruos los manejan jugadores |
| `setup-multiplayer-services` | Sesiones y red de Unity Gaming Services | Empuja otro stack distinto de Photon | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `setup-vivox-voice-chat` | Voz y texto Vivox | Paquete ausente. El GDD no pide voz | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `build-live-game` | Backend UGS: cuentas, Cloud Code, remote config, battle pass | Otro stack. Ranked está fuera de la demo | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `localization` | Tablas de idiomas | Paquete de Localization ausente. El GDD no pide i18n | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `implement-in-app-purchases` | IAP, Stripe, Coda | El GDD prohíbe pay-to-win | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `levelplay-unity-integration` | Anuncios LevelPlay | No está en el GDD | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `optimize-web` | WebGL y WebGPU | Objetivo Windows | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `2d-pixel-perfect` | Cámara 2D pixel perfect | Juego 3D | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `create-2d-physics` | Física 2D | Juego 3D | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `create-tile-palette-or-rule-tiles` | Tilemaps 2D | No hay tilemap de juego | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `sprite-editor` | Recortes de sprites | No hay sprites de juego | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `sprite-segment-3x3grid` | Analizar una textura 3x3 | Utilidad de sprite 2D | NO APLICABLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `manage-sprite-atlas` | Atlases de sprites | Útil si el HUD usa muchos sprites | POR VERIFICAR | Depende de D-09 y del volumen de iconos. No bloquea el MVP |
| `migrate-birp-to-urp` | Pasar Built-in a URP | El proyecto ya es URP | NO APLICABLE | Migrar otra vez no aporta |
| `new-unity-project` | Crear un proyecto nuevo | El proyecto ya existe | NO APLICABLE | Seguirlo crearía un segundo proyecto |
| `build-gtk` | Grafos de editor con Graph Toolkit | `required_editor_version: >=6000.6`. El proyecto es 6.5.6 | INCOMPATIBLE | Borrada del repositorio el 3 de noviembre de 2026 |
| `asset-transformer-toolkit` | Importación Pixyz / Industry Toolkit | Exige `com.unity.industry.toolkit` >= 4. No está instalado. El skill ordena detenerse | POR VERIFICAR | Solo si más adelante hay licencia y CAD. No instalarlo ahora |
| Unity Agent Plugin | Supuesto plugin de agente Unity | No está en `.cursor`, ni en los plugins de la sesión, ni como MCP | POR VERIFICAR | No hay evidencia de instalación. Lo más cercano es `unity-cli`, inactivo |
| Photon Fusion 2 | Red del juego. Topología cerrada: Host Mode | 2.1.4 Stable, build 2500. El 3 de noviembre de 2026 un Host de Editor y un Client Windows se unieron en Photon Cloud, spawnearon dos avatares y el Host despawneó al que salió | ÚTIL | Prueba de compilación y de sesión real. No es certificación oficial del editor. App ID en el asset local, fuera de git. Escena `Assets/_Project/00_Scenes/NetworkTest.unity` |
| MCP Miro | Tableros y diagramas | Presente en la sesión | ÚTIL | Opcional para un grafo visual. La fuente sigue siendo el repo |
| MCP Trello | Tableros de tareas | Presente en la sesión | ÚTIL | Opcional. El checklist maestro está en git |
| MCP Figma | Diseño de interfaz | Presente en la sesión. No hay archivo de Figma en el repo | POR VERIFICAR | Útil si David diseña el HUD ahí. El GDD no lo exige |
| Plugin Prisma | ORM de base de datos | Instalado en la caché de Cursor | NO APLICABLE | No hay base de datos en el stack |
| Skills de Cursor (`automate`, `canvas`, `create-rule`, `create-hook`, `create-skill`, `loop`, `origin`, `new-repo`, `sdk`, `share`, `split-to-prs`, `autopilot`, `review-bugbot`, `review-security`, `statusline`, `update-cursor-settings`) | Operar el IDE y el flujo git | Ejecutables como skills de Cursor | ÚTIL | Sirven al proceso. No implementan el juego. `create-rule` es el mecanismo usado para `.mdc` |
| Skills de Codex en `C:\Users\pc\.agents\skills` | Las mismas de producto más Vercel, shell, review, goal, subagentes | Existen en el perfil de Codex. Este repositorio no las referencia | REDUNDANTE | Duplican las skills de Cursor. `deploy-with-vercel` no aplica a un FPS de Unity |

`ui-imgui` y `ui-uitk` no duplican a `ui-ugui`: `ui` es el router y las otras tres son el destino. `optimize-audio` y `audio-setup-mixers` se reparten mezcla y coste. Eso no es redundancia.

## Qué usar y qué dejar fuera

Usar en el flujo de MEATGRINDER:

- Reglas de `.cursor/rules/` y `AGENTS.md`.
- `unity-package-management` y, cuando el CLI exista, `unity-cli`.
- `physics-3d-collision` para diagnósticos 3D.
- `ui` y después `ui-ugui` para la interfaz de jugador.
- `urp-postprocessing`, `audio-setup-mixers`, `optimize-audio` y `optimize-text-mesh-pro` en sus fases.
- `game-team-orchestrator` solo como mapa de responsabilidades y de handoff.
- Documentación oficial de Photon citada en el apéndice B del GDD. No hay skill local de Fusion.

Borradas del repositorio el 3 de noviembre de 2026, a petición de David:

- `setup-multiplayer-services`, `build-live-game`, `setup-vivox-voice-chat`.
- `levelplay-unity-integration`, `implement-in-app-purchases`, `localization`.
- `2d-pixel-perfect`, `create-2d-physics`, `sprite-editor`, `sprite-segment-3x3grid`, `optimize-web`, `create-tile-palette-or-rule-tiles`, `build-gtk`.

Siguen en el repositorio y quedan fuera del flujo de juego: `migrate-birp-to-urp`, `new-unity-project`, `initialize-ai-navigation`.
- Pipelines del orquestador (`game-brainstorm`, `game-start`, y el resto): no están instalados.
- Prisma y Vercel.
- Anuncios, IAP, voz y ranked.

`asset-transformer-toolkit`, `manage-sprite-atlas` y Figma se consultan solo si la tarea correspondiente aparece y sus dependencias están realmente instaladas.

## Actualización — 4 de noviembre de 2026

La fotografía del 2 de noviembre queda arriba. Esto es lo que cambió después, sin tocar la versión de Unity, URP ni Photon.

| Hecho | Valor observado |
|---|---|
| Editor de las pruebas | `6000.5.6f1`. Instalación de blancos: `grinder/Logs/combat-install.log`, línea `[Combat] Greybox targets ready.`, código 0 |
| EditMode | 31/31. Combate 14, movimiento 17. `Documentation/test-results/combat-editmode.xml` |
| PlayMode | 7/7. `ShotgunDamagesTheOpenTargetAndNotTheHiddenOne` y `RocketMovesAndSparesTheCoveredTarget` incluidos. Movimiento 5/5. `Documentation/test-results/combat-playmode.xml` |
| Escena de build | `NetworkTest`, `SampleScene` y `Greybox` |
| Combate en Greybox | `CombatRange` con cuatro blancos y un muro. `LocalPlayer` con escopeta y salud. Sin lanzacohetes en la escena |
| Red en el gameplay | `LocalPlayer` no tiene `NetworkObject`. El daño lo aplica `DamageResolver` local |
| Pasada manual | No realizada. F2-07 en REVIEW |

Los apartados de arriba que dicen «cero scripts de juego» y «Photon no instalado» describen el 2 de noviembre. El 3 de noviembre entró Fusion 2.1.4 y el movimiento. El 4 de noviembre entró la escopeta local.

## Actualización — 5 de noviembre de 2026

Sensación de movimiento y ciclo del arma. No cambió Unity, URP ni Photon. El detalle está en `MOVEMENT_WEAPON_REFERENCE_ANALYSIS.md`.

| Hecho | Valor observado |
|---|---|
| EditMode | 36/36. `Documentation/test-results/feel-editmode.xml` |
| PlayMode | 7/7. `Documentation/test-results/feel-playmode.xml` |
| Movimiento | Wish de aire 2,8. Tope 32. `AirControl` 0. Buffer de salto al pulsar, no al mantener |
| Armas | Escopeta con `DrawDuration` 0,18 s. Daño, perdigones y cadencia iguales que el 4 de noviembre. Sin rifle y sin lanzacohetes en la escena |
| Greybox | `MovementCourse` al oeste. `Shotgun_Close` sigue en la galería |
| Pasada manual | No realizada. F2-07 sigue en REVIEW |

## Actualización — 9 de noviembre de 2026 (alcance + contraste de código)

Redefinición documental a juego completo: `GDD_SCOPE_ADDENDUM.md`, `FULL_GAME_DEVELOPMENT_PLAN.md`, `IMPLEMENTATION_STATUS_AUDIT.md`, checklist reescrito. **Sin cambios de gameplay autorizados en esta pasada.**

| Hecho | Valor observado |
|---|---|
| HEAD | `992bb92` — armor/pickups/rocket presentation |
| Commits tras auditoría de arsenal | Sí: el tip incluye pickups/rocket respecto a estados previos; la auditoría de implementación del 9 nov los recontrasta |
| Lanzacohetes | Asset + código + test artificial; no en `LocalPlayer` loadout; spawner null → PARTIALLY_IMPLEMENTED |
| Pickups / PowerUpManager | Clases presentes; ApplyPickup power-up vacío; manager no cableado al resolver en escena → PARTIALLY_IMPLEMENTED |
| Melee | Solo `DamageType.Melee` → NOT_STARTED |
| Monstruos / Boot / M01 / Ranked | NOT_STARTED |
| Fusion gameplay | Solo sonda NetworkTest → F3-02 VALIDATED como sonda; resto NOT_STARTED |
| Cambios locales | `IDamageModifiers` + asmdef (ciclo Combat↔Pickups); no descartar |
| Suite reejecutada este día | No |
| % avance juego completo | ~16–18 % (ver `PROGRESS.md`) |
