# Disponibilidad y ocupación de horarios y aulas

**Tarea:** M6-12 (disponibilidad y ocupación).
**Requisitos relacionados:** RF27, RI16, RF17, RNF01 del diseño de la base de datos.
**Acuerdos:** [reglas de horarios](../../reglas/reglas-negocio-m6.md) e
[identidad y permisos](../../reglas/identidad-y-permisos-m6.md).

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
| `page`, `pageSize` | No          | Según el [contrato común](../contrato-api.md#respuestas-de-listados).                   |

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
          "programaNombre": "Informática",
          "periodo": "01-09-2026 - 31-01-2027",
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
horarios que tienen al menos una clase que se solape con la franja. Incluye las
imparticiones completas de todos los estados que ocupan un aula;
actualmente la restricción de aulas no distingue estados: todo horario con imparticiones completas ocupa sus aulas, también `RECHAZADO` o `CANCELADO` (punto abierto en [Revisión del jefe y regeneración vinculada](revisiones.md#puntos-abiertos)). Esto es coherente con
la restricción de solapamiento de aulas, que también protege esos horarios.

```json
{
  "items": [
    {
      "horarioId": "uuid",
      "programaId": "uuid",
      "programaNombre": "Informática",
      "periodo": "01-09-2026 - 31-01-2027",
      "estado": "GENERADO",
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

Se ordena por identificador de horario; el filtro de programa se aplica antes de paginar.

## Validaciones y errores

- `400`: `fecha` o franja ausentes o con formato inválido; `horaInicio` no
  anterior a `horaFin`; `estado` distinto de `libre` u `ocupada`; paginación
  fuera de rango. La respuesta sigue Problem Details.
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

**Índice (PostgreSQL).** `IX_BLOQUE_EN_HORARIO_Disponibilidad` indexa fecha,
horas, aula y horario para imparticiones completas.

**Caché en aplicación (.NET).** Caché en memoria durante dos minutos, con clave
por versión, fecha, franja, filtros y página. Solo contiene datos generales.
Cada consulta lee la versión desde PostgreSQL y obtiene el resto de los datos
en una misma transacción de lectura repetible.

**Invalidación.** Disparadores transaccionales incrementan una versión global
al cambiar cualquiera de las siguientes tablas, incluso desde otra instancia:

- crear, modificar o eliminar una impartición (fecha, hora, aula);
- crear o regenerar un horario, o cambiar su estado si el resultado depende
  de él;
- crear o editar un aula (edificio, capacidad);
- crear, editar o eliminar un programa, cuyo nombre aparece en la respuesta.

Las claves de versiones anteriores dejan de usarse; expiran como máximo en dos minutos.
La versión es una única fila global: simplifica la coherencia entre instancias,
pero serializa brevemente las escrituras que invalidan la caché. La medición
documentada es de lecturas y no evalúa cargas intensivas de escritura.

La carga, el entorno, las mediciones con y sin caché y sus límites se describen
en [Rendimiento de disponibilidad](../../rendimiento/disponibilidad.md).

## Fuera de alcance

- Reservar o asignar aulas desde esta consulta (corresponde a M6-07).
- Mostrar quién imparte o recibe cada clase.
- Cargar el histórico en ClickHouse (RF46).
- Clasificar aulas por tipo.

## Decisiones de representación

- La franja es un intervalo libre dentro de un mismo día.
- `AULA` solo tiene edificio y capacidad; la respuesta conserva `aulaId` para
  distinguir aulas con los mismos datos.
- `page` empieza en 1 y `pageSize` admite entre 1 y 100.
