# Plan de rediseño de Timeblock

## Objetivo y alcance

Crear una interfaz académica clara, actual y coherente para gestionar bloques, generar y revisar horarios, registrar asistencia, atender solicitudes y consultar reportes. El diseño debe ser sencillo y cuidado, no una colección de formularios y tablas genéricas. Las decisiones funcionales deben respetar la orientación del curso 2026–2027 y las reglas y permisos existentes; la API sigue siendo la autoridad de autorización. No inventar datos, métricas, permisos, nombres de aulas ni funcionalidades.

## Dirección visual

- Concepto: espacio académico organizado, humano y práctico.
- Verde oscuro de navegación `#123D36`, verde de acción `#28745C`, fondo cálido muy claro `#F5F7F5`, superficies blancas, títulos `#17312A`, texto secundario `#5D6F68` y bordes `#DDE5DF`; ajustar según contraste medido.
- Tipografía legible, jerarquía clara, espacio basado en 4/8/12/16/24/32 px, radios moderados y sombras discretas. No usar texto diminuto ni decoración innecesaria.
- Adoptar `lucide-react`: SVG profesionales coherentes, importaciones puntuales, iconos decorativos ocultos a lectores de pantalla y nombres accesibles en botones de icono.
- Una acción principal por contexto; distinguir acciones secundarias y destructivas. Estados de carga, vacío, error, éxito y permisos deben estar diseñados.
- Responsive a 320–400 px, tablet, escritorio, altura reducida y zoom 200 %. Tablas semánticas con desplazamiento localizado; navegación y controles accesibles con teclado.

## Invariantes de negocio

- El administrador gestiona personas, perfiles, programas, asignaturas, matrícula y cuentas; conservar controles contra duplicados y asignación doble.
- El coordinador crea y clasifica bloques, genera horarios con parámetros, valida según autorización, consulta horarios y atiende asistencia y solicitudes según permisos.
- El jefe revisa y aprueba o solicita nueva generación; validar y revisar son etapas distintas. Los criterios textuales del jefe no deben presentarse como interpretados automáticamente si no lo son.
- El estudiante consulta asignaciones, asistencia y disponibilidad, solicita cambios y puede pedir apoyo autorizado. Preservar histórico, trazabilidad y restricciones de acceso.
- Conservar los seis informes requeridos, resultados en tablas y gráficos, ordenación adecuada sobre el conjunto correspondiente y exportación PDF para los roles autorizados. No prometer funcionalidades que el contrato no proporcione.
- Mantener sincronización y almacenamiento analítico existentes, reglas de disponibilidad, formato y significado de datos y exportaciones.

## Hallazgos que deben abordarse

1. El enlace de corrección apunta a `/horarios/:horarioId/corregir`, pero la ruta no aparece registrada. Comprobar y corregir con pruebas de permisos, autoría y estado.
2. Una combinación de filtros de asistencia del estudiante puede llamar a una ruta de impartición restringida. Mantener las consultas del estudiante dentro de su alcance autorizado y probar filtros con y sin estado.
3. La solicitud permite posponer el coordinador de apoyo, pero debe verificarse que el seguimiento permita elegirlo o cambiarlo cuando el backend lo autorice.
4. La jefatura necesita una entrada clara a horarios pendientes de revisión, separada del historial; el coordinador necesita distinguir sustituciones pendientes.
5. Personas y algunos catálogos cargan solo el primer lote de 100. Usar paginación y búsquedas completas donde el contrato lo permita.
6. Sustituir UUID como información principal por nombres, períodos y acciones contextuales cuando existan datos fiables. Mantener referencias y alternativas explícitas cuando el modelo no tenga una etiqueta de aula o el perfil no tenga permiso para resolverla.
7. Revisar ordenación por columna, alcance de resúmenes y PDFs, datos nulos, gráficos limitados a 20 puntos y filtros aplicados frente a borradores.
8. Evitar errores silenciosos de sesión, creación parcialmente guardada, cierre confuso durante peticiones y estados vacíos sin siguiente acción.

## Fases y criterios de salida

### 0. Inventario
Recorrer los cuatro perfiles con datos demo; registrar rutas, acciones, permisos, estados, capturas y las seis demandas de reportes. Reproducir los fallos anteriores. No alterar bases existentes para crear la muestra.

### 1. Muestra visual
Definir la dirección e implementarla en login, navegación, inicio y listado de horarios, en escritorio y móvil. Validar la muestra antes de extenderla. No construir métricas ficticias ni cambiar reglas.

### 2. Fundamentos
Extraer estilos globales alojados en hojas de página; consolidar tokens, botones, formularios, mensajes, tablas, paginación, badges, pestañas y modales. Unificar sesión, navegación activa y estados recuperables; comprobar que el backend continúa autorizando.

### 3. Estructura y navegación
Completar sidebar, menú móvil, identidad de sesión, accesos rápidos por rol y cabeceras. Corregir rutas y acciones presentadas a perfiles inadecuados. Teclado, foco, scroll y adaptabilidad verificados.

### 4. Administración
Rediseñar personas, cuentas, programas, asignaturas, matrículas y aulas. Paginación y búsqueda reales; identidad legible; relaciones comprensibles; bajas y acciones destructivas explicadas; preservar semántica de contraseñas y permisos. Resolver o comunicar guardados parciales.

### 5. Coordinación
Rediseñar banco de bloques, generación por secciones, resumen previo, selección ordenada de candidatos, franjas, listado y detalle de horarios. Mantener parámetros, autorización, transiciones y capacidad de consultar horarios permitidos. Mejorar comparación al regenerar y trazabilidad.

### 6. Jefatura
Hacer visibles horarios pendientes, historial de revisiones y contexto del horario. Revisar, aprobar o solicitar nueva generación conservando validaciones, observaciones y enlaces al sustituto.

### 7. Estudiante y asistencia
Rediseñar mis horarios, consulta de asistencia, solicitudes, apoyo y disponibilidad con nombres comprensibles. Corregir consulta prohibida. Explicar filtros aplicados, registro ausente y resultados del cambio. Mantener controles de alcance del servidor y exportación personal.

### 8. Reportes y PDF
Inventariar y cubrir las seis demandas: horarios generados, bloques más impartidos, horarios validados, asistencia por complejidad, comparación de programas y correlación/inasistencia/solicitantes. Verificar orden de cada columna, paginación, filtros, gráficos, nulos y límites. Comprobar el contenido de PDF reales y alcance por rol.

### 9. Validación final
Ejecutar `pnpm lint`, `pnpm test:run`, `pnpm build` y pruebas backend si se modifican contratos. Probar recorridos, errores, vacíos, accesibilidad, teclado, datos largos y permisos por rol; comprobar capturas en móvil y escritorio y PDF reales. Documentar lo no comprobado. Integrar en `develop` local solo tras revisión, sin push salvo petición explícita.

## Paralelización y Git

Partir de `develop` local en `rediseno/ui-academica`. Definir primero componentes y diseño compartidos. Después repartir módulos entre agentes: fundamentos/shell, administración, coordinación/jefatura, estudiante/asistencia y reportes/PDF. Para trabajo paralelo persistente utilizar ramas y worktrees aislados; no permitir que varios agentes editen simultáneamente las mismas hojas o contratos compartidos. Una persona/agente integrador revisa diferencias, permisos, estilos, conflictos y pruebas antes de integrar. No alterar ni sobrescribir cambios ajenos.

## Criterio general de aceptación

La aplicación debe permitir que cada rol identifique sus tareas, complete los flujos principales con nombres legibles y entienda estados y resultados. Debe conservar todas las reglas, históricos, permisos y funcionalidades requeridas. Una compilación correcta por sí sola no demuestra calidad visual ni funcional.

## Avance de implementación

- Se ha extendido la línea visual aprobada a administración, coordinación, jefatura, estudiante, asistencia y reportes, con Lucide y acciones de tabla por iconos con nombre accesible.
- Se han registrado la ruta de corrección, corregido la consulta de asistencia del estudiante, añadido la gestión posterior del apoyo y separado pendientes de revisión del historial. Personas utiliza búsqueda y paginación de servidor.
- La selección del horario en asistencia del estudiante usa sus asignaciones; el identificador de bloque permanece como filtro avanzado porque la respuesta de clases no proporciona su identificador junto al nombre. Los resultados históricos todavía pueden mostrar identificadores: resolverlos requiere ampliar o enriquecer datos autorizados sin inventar nombres.
- El alta de cuentas se abre bajo demanda. Los fundamentos CSS de módulos y formularios se cargan explícitamente desde el punto de entrada.
- Hay verificaciones automáticas y un recorrido visual inicial con las cuentas demo en escritorio y móvil. Se consultaron los cinco reportes desde las sesiones de coordinación y jefatura y se verificó que sus PDF responden con texto extraíble; el informe de asistencia agrupa varias de las seis demandas. Esto no comprueba el contenido completo ni la equivalencia de cada filtro y orden del PDF. Antes de dar por completada la validación se deben comprobar con datos variados cada flujo, la ordenación de todas las columnas y el contenido de los PDF; tampoco se ha validado exhaustivamente cada rol, cada estado ni lector de pantalla.
- La rama de rediseño sigue separada de `develop`; integrar solo después de revisar el alcance y las comprobaciones finales.
