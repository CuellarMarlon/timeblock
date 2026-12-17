# ESQUEMA_LLAVE y referencias restantes (M6-21)

**Issue:** #102. **Diseño:** §6.6, §6.9 y §7.2.21 del [diseño de la base de datos](../Diseño%20de%20la%20Base%20de%20Datos.pdf). **Antecedentes:** discrepancia D6 de la [cobertura del diseño en M5](cobertura-diseno-m5.md#discrepancias-y-riesgos) y punto 5 del [plan de M6](../planificacion/plan-m6.md).

Este documento analiza qué significa una fila de `ESQUEMA_LLAVE` y cómo podría alimentarse, antes de crear operaciones o datos, como pide la issue. También revisa las referencias que faltaban en el esquema.

## Qué dice el diseño

- §6.6 calcula una clave candidata del esquema universal U:
  `KU = {idPersona, idCoordinador, fechaInicio, fecha, fechaAsignacion, idBloque, idValidacion, idRevision, idSolicitud}`.
  Ninguna de las relaciones sintetizadas R1–R15 la contiene, así que se añade `R16 = ESQUEMA_LLAVE(KU)`.
- §6.9.1 aplica el criterio clásico de síntesis: una descomposición en 3FN que incluye una relación con una clave candidata de U es sin pérdida de unión respecto de F.
- §6.9.2 materializa R16 como tabla física.
- §7.2.21 fija su clave primaria (las nueve columnas), exige que todas sean obligatorias y pide que «las claves foráneas que correspondan» referencien las relaciones base.

El diseño no dice cuándo se inserta una fila ni qué hecho representa.

## Referencias

Una columna puede referenciar una relación base solo si por sí sola es la clave de esa relación, o si R16 contiene la clave completa. No se supone que una fecha aislada identifique una asignación o una autorización.

| Columna           | Referencia                           | Motivo                                                                                                   |
| ----------------- | ------------------------------------ | -------------------------------------------------------------------------------------------------------- |
| `idPersona`       | `PERSONA(idPersona)`                 | Clave de PERSONA.                                                                                        |
| `idCoordinador`   | `COORDINADOR(idCoordinador)`         | Clave de COORDINADOR.                                                                                    |
| `fechaInicio`     | `FECHA(fecha)`                       | La clave de COORDINADOR_EN_PROGRAMA es `(idCoordinador, idPrograma, fechaInicio)` y R16 no tiene `idPrograma`. |
| `fecha`           | `FECHA(fecha)`                       | La clave de una impartición es `(idHorario, idBloque, fecha)` y R16 no tiene `idHorario`.                |
| `fechaAsignacion` | Ninguna                              | La clave de HORARIO_ESTUDIANTE es `(idEstudiante, idHorario, fechaAsignacion)`; R16 no tiene las otras dos. No hay relación FECHA de instantes. |
| `idBloque`        | `BLOQUE_CONTENIDO(idBloque)`         | Clave de BLOQUE_CONTENIDO.                                                                               |
| `idValidacion`    | `VALIDACION(idValidacion)`           | Clave de VALIDACION. **Añadida en #102.**                                                                |
| `idRevision`      | `REVISION(idRevision)`               | Clave de REVISION. **Añadida en #102.**                                                                  |
| `idSolicitud`     | `SOLICITUD_CAMBIO(idSolicitud)`      | Clave de SOLICITUD_CAMBIO. **Añadida en #102.**                                                          |

Todas las referencias usan borrado restringido, como el resto del esquema. La migración `EsquemaLlaveReferencias` añade las tres que faltaban, con sus índices, y un comentario en la tabla que remite a este documento.

**Resto del esquema:** se compararon las claves foráneas de §7.2.2–§7.2.20 con las de la base migrada (`pg_constraint`), y ya existen todas. Esto incluye las compuestas de HORARIO, VALIDACION y ASISTENCIA. Además de las del diseño, hay referencias de protección que añadió M6:

- de BLOQUE_EN_HORARIO a BLOQUE_PROGRAMA y a `HORARIO(idHorario, idPrograma)`;
- de VALIDACION a `HORARIO(idHorario, idPrograma)`;
- de COORDINADOR_EN_PROGRAMA, sobre `fechaFin`, a FECHA.

Las únicas referencias pendientes eran las tres de R16.

## Qué significaría una fila

R16 es la proyección de U sobre KU. Una fila sería la parte clave de una tupla del esquema universal. Esa tupla reuniría en un mismo hecho:

- una persona y una autorización de coordinador (por su coordinador y su fecha de inicio);
- una impartición (por su bloque y su fecha);
- una asignación (por su fecha);
- una validación, una revisión y una solicitud de cambio.

La síntesis supone que la base es la descomposición de una única instancia de U (hipótesis de la relación universal). La aplicación no registra los hechos así:

- Cada relación se alimenta por su propio caso de uso.
- Una validación, una revisión y una solicitud pueden referirse a horarios distintos, o no existir todavía.
- Ningún evento del negocio produce a la vez los nueve valores. Una tupla de U que los reúna no describe nada que el usuario haya hecho.

## Cómo podría alimentarse

**A. Reunión o producto de las relaciones:** insertar las combinaciones que aparecen al reunir todas las relaciones.

- Las relaciones comparten pocos atributos, así que el resultado crece multiplicativamente (personas × autorizaciones × imparticiones × …) o queda vacío.
- Las filas no tendrían significado y la tabla crecería con cada operación de cualquier módulo.
- **Descartada.**

**B. Una fila por solicitud de cambio, derivada:**

- Se tomarían el estudiante como `idPersona`, el horario original para la validación, la revisión y las imparticiones, la asignación vigente en la fecha de solicitud y la autorización del generador.
- Exige elecciones que el diseño no hace:
  - qué persona representa `idPersona`;
  - qué coordinador y autorización (el generador, el validador o el resolutor);
  - qué hacer cuando el horario tiene varias imparticiones o validaciones (una fila por combinación);
  - cómo se mantiene la fila cuando cambian esas relaciones.
- Además, una solicitud sobre un horario aprobado siempre tiene revisión, pero R16 exige los nueve valores. El criterio decidiría qué solicitudes quedan fuera.
- **No se implementa sin un acuerdo del equipo**, porque sería una interpretación propia y no del PDF.

**C. Conservar la tabla vacía, con la clave y las referencias completas:**

- Cumple §6.9.2 y §7.2.21: la relación existe físicamente, con su clave de nueve columnas obligatorias y las referencias que corresponden.
- No inserta combinaciones arbitrarias.
- **Decisión confirmada para el cierre de M6:** conservar la tabla físicamente vacía,
  con clave y referencias completas. No se insertarán combinaciones sin significado
  de negocio. Una futura necesidad de alimentarla deberá especificar otra semántica
  y actualizar el modelo y sus pruebas.

## Pérdida nula de unión: alcance

El criterio de §6.9 es una propiedad del **esquema**: para toda instancia r de U que satisfaga F, r es la reunión de sus proyecciones sobre R1–R21. No es una propiedad de los datos almacenados.

- La base no guarda una instancia de U: guarda relaciones alimentadas por separado.
- Con R16 vacía, la reunión natural de las 21 relaciones es vacía. Esto no indica pérdida de datos, porque nunca se almacenó una tupla de U.
- Tampoco se gana nada con rellenar R16 solo para que la reunión no sea vacía: las tuplas reconstruidas serían las combinaciones de la opción A.
- Por tanto, **no se afirma que la base tenga pérdida nula de datos reales solo porque la tabla exista.** La justificación formal del PDF se mantiene para la descomposición, y la integridad de los datos reales la dan las claves, las referencias y las reglas RII de cada relación.

**Discrepancia con el PDF:** §6.9.2 concluye que, como R16 se materializa, «la descomposición implementada tiene pérdida nula de unión». Esa frase solo vale en el sentido formal anterior. Para una afirmación sobre datos reales, R16 debería alimentarse con instancias de U, y la aplicación no las produce.

## Pruebas

- `EsquemaLlaveIntegrationTests` usa una validación, una revisión, una asignación y una solicitud reales, creadas con sus reglas, y deshace todo al terminar. Comprueba:
  - que una fila que referencia filas existentes se acepta;
  - la clave primaria;
  - la obligatoriedad de las nueve columnas;
  - que cada referencia rechaza un valor inexistente;
  - que no se pueden borrar una solicitud o una validación referenciadas.

  También muestra que `fechaAsignacion` acepta un instante sin asignación, porque no tiene referencia.
- `TimeblockDbContextModelTests` comprueba en el modelo las ocho referencias y que `fechaAsignacion` no tiene ninguna.
- La prueba general de persistencia de M4 insertaba una fila con identificadores inventados de validación, revisión y solicitud. Se quitó porque era una combinación arbitraria y ahora la rechazan las referencias.

## Para aplicar la migración

Ningún caso de uso escribe en `ESQUEMA_LLAVE`. Aun así, antes de migrar una base existente conviene comprobar que esté vacía:

```sql
SELECT count(*) FROM "ESQUEMA_LLAVE";
```

Si tuviera filas con validaciones, revisiones o solicitudes inexistentes, `EsquemaLlaveReferencias` fallaría al crear las claves foráneas. Esas filas no se borran automáticamente: habría que revisarlas.
