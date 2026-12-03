# Disponibilidad y ocupación de horarios y aulas

**Tarea:** M6-12 (disponibilidad y ocupación).
**Requisitos relacionados:** RF27, RI16, RF17, RNF01 del diseño de la base de datos.
**Acuerdos:** [reglas de horarios](../reglas/reglas-negocio-m6.md) e
[identidad y permisos](../reglas/identidad-y-permisos-m6.md).
**Estado:** contrato **asumido por el frontend**, pendiente de implementar en el
backend. Si el backend cambia algo, debe actualizar este documento.

Estudiantes y coordinadores consultan qué aulas y horarios están libres u
ocupados en una fecha y una franja horaria. La consulta muestra información
general (programa, período, aula, fecha e intervalo) y **nunca datos personales
de otras personas**: ni listas de estudiantes, ni asistencia, ni nombres de
coordinadores.

## Conceptos

- **Franja:** un intervalo `horaInicio`–`horaFin` dentro de una `fecha`. La
  elige quien consulta. (Propuesta: el diseño no define franjas fijas.)
- **Ocupación:** una impartición (`BLOQUE_EN_HORARIO`) con aula, fecha, hora de
  inicio y hora de fin.
- **Aula ocupada en una franja:** tiene al menos una impartición, en esa fecha,
  cuyo intervalo se solapa con la franja consultada.
- **Solapamiento:** dos intervalos se solapan si `inicioA < finB` y
  `inicioB < finA`. Los intervalos **contiguos no se solapan** (RII04): una
  impartición de 08:00 a 09:30 no ocupa la franja 09:30–11:00.
- **Aula libre:** no tiene ninguna impartición que se solape con la franja.
- Solo cuentan las imparticiones **completas** (con aula, hora de inicio y hora
  de fin). Las que aún no tienen aula no ocupan ninguna.

## Endpoints

| Método y ruta                      | Resultado                                                    |
| ---------------------------------- | ------------------------------------------------------------ |
| `GET /api/disponibilidad/aulas`    | Estado de cada aula (libre u ocupada) en una fecha y franja. |
| `GET /api/disponibilidad/horarios` | Horarios con clases en una fecha y franja.                   |

Solo lectura. No hay `POST`, `PUT` ni `DELETE`.

## `GET /api/disponibilidad/aulas`

`GET /api/disponibilidad/aulas?fecha=2026-09-14&horaInicio=08:00&horaFin=09:30&edificio=Edificio&estado=libre&page=1&pageSize=20`

| Parámetro          | Obligatorio | Descripción                                                                             |
| ------------------ | ----------- | --------------------------------------------------------------------------------------- |
| `fecha`            | Sí          | Fecha en formato `AAAA-MM-DD`.                                                          |
| `horaInicio`       | Sí          | Hora en formato `HH:mm`.                                                                |
| `horaFin`          | Sí          | Hora en formato `HH:mm`; debe ser posterior a `horaInicio`.                             |
| `edificio`         | No          | Texto contenido en el edificio, sin distinguir mayúsculas (igual que `GET /api/aulas`). |
| `estado`           | No          | `libre` u `ocupada`. Si se omite, se devuelven ambas.                                   |
| `page`, `pageSize` | No          | Según el [contrato común](contrato-api.md#respuestas-de-listados).                      |

Orden fijo: `edificio`, `capacidad`, `id`, para que la paginación sea estable.
El filtro `estado` se aplica **antes de paginar y contar**.

Respuesta `200 OK`:

```json
{
  "items": [
    {
      "aulaId": "uuid",
      "edificio": "Edificio A",
      "capacidad": 30,
      "ocupada": true,
      "ocupaciones": [
        {
          "horarioId": "uuid",
          "programaId": "uuid",
          "periodo": "09-2026 - 01-2027",
          "fecha": "2026-09-14",
          "horaInicio": "08:00",
          "horaFin": "09:30"
        }
      ]
    },
    {
      "aulaId": "uuid",
      "edificio": "Edificio B",
      "capacidad": 45,
      "ocupada": false,
      "ocupaciones": []
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 2
}
```

- `ocupaciones` lista solo las imparticiones que se solapan con la franja.
- `capacidad` es informativa: no limita estudiantes (§7.4 del diseño).
- No se devuelve ningún dato de personas, bloques de contenido, asistencia ni
  asignaciones.

## `GET /api/disponibilidad/horarios`

`GET /api/disponibilidad/horarios?fecha=2026-09-14&horaInicio=08:00&horaFin=09:30&programaId=uuid&page=1&pageSize=20`

Mismos parámetros de fecha y franja, más `programaId` (opcional). Devuelve los
horarios **aprobados** que tienen al menos una clase que se solape con la
franja.

```json
{
  "items": [
    {
      "horarioId": "uuid",
      "programaId": "uuid",
      "periodo": "09-2026 - 01-2027",
      "estado": "APROBADO",
      "clases": [
        {
          "aulaId": "uuid",
          "fecha": "2026-09-14",
          "horaInicio": "08:00",
          "horaFin": "09:30"
        }
      ]
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1
}
```

Pregunta abierta (decisión 2): si debe limitarse a `APROBADO` o incluir otros
estados. El frontend asume `APROBADO`, que son los asignables a estudiantes.

## Validaciones y errores

- `400`: `fecha` o franja ausentes o con formato inválido; `horaInicio` no
  anterior a `horaFin`; `estado` distinto de `libre` u `ocupada`; paginación
  fuera de rango. Los errores de campo van en `errors`, como en el resto de la
  API.
- `401`: sin sesión válida.
- `403`: no se prevé para esta consulta, porque todos los roles pueden
  consultarla. Se reserva por si cambian los acuerdos.

## Permisos

Cualquier usuario con sesión puede consultar: administrador, coordinador, jefe
de departamento y estudiante. La comprobación es del servidor.

## Privacidad

La respuesta nunca incluye: nombres ni identificadores de personas, listas de
estudiantes, asistencia, solicitudes de cambio ni identificadores de cuentas.
El criterio se prueba con una consulta de cada rol y comprobando que el cuerpo
no contiene esos datos.

## Requisitos de rendimiento (RNF01)

Responder en **menos de un segundo** bajo consultas concurrentes.

**Índices (PostgreSQL).** Propuesta, a validar con `EXPLAIN ANALYZE`:

- `BLOQUE_EN_HORARIO (fecha, "idAula", "horaInicio", "horaFin")`, filtrando por
  `idAula IS NOT NULL` y `horaInicio IS NOT NULL`.
- `AULA (edificio)` si el filtro por edificio lo necesita.
- Revisar que la restricción de aula, fecha y hora de inicio ya existente
  (`UX_BLOQUE_EN_HORARIO_AulaFechaHoraInicio`) no sea suficiente por sí sola.

**Caché en aplicación (.NET).** Caché en memoria de las consultas de alta
demanda, con clave por `fecha`, franja y filtros. La caché guarda el resultado
completo, antes de aplicar permisos por usuario; como la consulta no contiene
datos personales, es la misma para todos los roles.

**Invalidación.** Debe invalidarse cuando cambie algo que afecte al resultado:

- crear, modificar o eliminar una impartición (fecha, hora, aula);
- crear o regenerar un horario, o cambiar su estado si el resultado depende
  de él;
- crear o editar un aula (edificio, capacidad).

Si una invalidación fina es difícil, se acepta invalidar por fecha o toda la
caché, y una expiración corta como respaldo. Debe documentarse qué se eligió.

**Medición.** Documentar en `docs/rendimiento/disponibilidad.md`:

- Entorno: equipo, CPU, memoria, versión de .NET, PostgreSQL y SO.
- Datos de prueba: cantidad de aulas, horarios e imparticiones.
- Carga: número de usuarios concurrentes, peticiones totales y herramienta
  usada.
- Resultados: mediana, percentil 95 y máximo, con y sin caché, y el resultado
  frente al límite de 1 s.

## Fuera de alcance

- Reservar o asignar aulas desde esta consulta (corresponde a M6-07).
- Mostrar quién imparte o recibe cada clase.
- Cargar el histórico en ClickHouse (RF46).
- Clasificar aulas por tipo.

## Decisiones pendientes

1. **Franja libre o franjas fijas.** Se asume un intervalo libre elegido por el
   usuario. Si el centro define franjas fijas, habría que ofrecerlas como lista.
2. **Estados de horario incluidos** en `disponibilidad/horarios`.
3. **Identificación de las aulas.** `AULA` solo tiene edificio y capacidad; dos
   aulas del mismo edificio y capacidad se ven iguales. Mientras no haya nombre
   o número, la pantalla las distingue por orden y datos disponibles.
4. **Estrategia de invalidación** de la caché (fina, por fecha o total).
5. **Topes de paginación** y de franja (por ejemplo, un día completo como
   máximo).
