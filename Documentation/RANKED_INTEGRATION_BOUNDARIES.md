# Ranked — fronteras de integración

3 de diciembre de 2026. Alcance REQUIRED: R-01–R-04. Este documento describe la integración pendiente; no acredita un servicio operativo ni habilita la cola competitiva.

## Confianza

Fusion Host Mode mantiene la autoridad de gameplay de la sesión, pero un host controlado por un jugador no es una autoridad confiable para alterar MMR. El cliente y el host no pueden escribir directamente rango, recompensas ni resultados definitivos. Ranked permanece deshabilitado hasta disponer de un mecanismo de verificación de resultados independiente y desplegado, además de identidad, persistencia y cola. La elección de proveedor y de ese mecanismo queda pendiente; no se cambia el stack de red actual.

## Responsabilidades necesarias

- Identidad: autenticación persistente emitida por un servicio; credenciales y secretos de servicio nunca se incluyen en el cliente.
- Cola: recibe solicitudes autenticadas, aplica las reglas de región, latencia y composición y asigna una partida con identificador único. Las tolerancias y tiempos son PENDIENTE de decisión y medición.
- Resultado: recibe evidencia mediante un canal autenticado de una autoridad confiable, valida participantes, versión de reglas, estado de la partida, abandonos y duplicados antes de aceptar el resultado. La existencia de una firma del host jugador, por sí sola, no demuestra que el resultado sea legítimo.
- Persistencia: registra de forma transaccional el resultado, la versión del algoritmo y los cambios de MMR una sola vez por partida; conserva historial, auditoría y gestión de rectificaciones. El cliente consulta su estado, pero no lo establece.
- Temporadas: fechas y reglas configurables en el servicio, historial y rango máximo; reinicio parcial solo si se decide. Las recompensas son cosméticas y no afectan al combate.
- Operación: observabilidad, herramientas de moderación, gestión de errores y recuperación de solicitudes repetidas. Los criterios para invalidar partidas y sancionar abandonos están PENDIENTES.

## Reglas pendientes y validación

La fórmula de MMR y sus parámetros no están aprobados: el resultado de equipo debe pesar más que las estadísticas individuales, ajustado por la diferencia prevista entre equipos. Daño, bajas y asistencias no deben premiar el abandono de objetivos. La fórmula, rangos, ventanas de emparejamiento, gestión de abandonos y despliegue requieren decisiones y pruebas antes de activar Ranked.

La aceptación requiere partidas reales, servicios desplegados, identidad y persistencia verificadas, pruebas de repetición y concurrencia de resultados, manipulación de cliente/host, desconexiones, integridad del historial, temporadas y funcionamiento de 2v2/4v4. Las pruebas de código aislado no sustituyen el flujo completo ni una autoridad confiable.
