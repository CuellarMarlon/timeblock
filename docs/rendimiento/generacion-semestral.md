# Generador semestral: diseño y rendimiento

**Alcance:** [M6-09 (#90)](https://github.com/CuellarMarlon/timeblock/issues/90). **Contrato:** [Generación de horarios](../api/endpoints/generacion-horarios.md). **Reglas:** [Reglas de horarios para M6](../reglas/reglas-negocio-m6.md), sección 2.

El generador es código de dominio puro (`GeneradorSemestral`, sin acceso a datos ni reloj externo); la comprobación independiente está en `ValidadorProgramacion`. Es determinista: los mismos datos producen la misma programación.

## Qué garantiza

| Resultado | Cuándo se produce | Respuesta HTTP |
|---|---|---|
| `Generado` | Se encontró una programación que cumple **todas** las condiciones obligatorias (cantidad, proporciones, cobertura, complejidad, orden, claves, plantilla semanal y disponibilidad de aulas). Antes de devolverla se verifica con `ValidadorProgramacion`. | `201` / `200` |
| `SinSolucion` | El análisis fue exhaustivo y ninguna programación cumple las condiciones. Informa los campos implicados. | `409` `generacion/sin-solucion` |
| `Interrumpida` | No se encontró programación y **no** se pudo comprobar que no exista: se alcanzó el límite técnico (2 000 000 nodos o 10 s) o el análisis no cubre por completo la combinación de franjas y aulas. | `503` `generacion/busqueda-interrumpida` |

Ningún resultado parcial se persiste: la creación y la regeneración son atómicas.

`optimizacionCompleta` es `true` solo si se **demostró** que no existe mejor programación (todas las imparticiones con bloques distintos posibles y cero cambios de tipo). En el resto de casos la programación es válida pero la segunda preferencia (estabilidad del tipo) es de **mejor esfuerzo**: la búsqueda local no demuestra optimalidad.

## Cómo funciona

1. **Aulas.** Para cada franja se calculan las fechas en que cada aula está libre (intervalos semiabiertos; los contiguos no chocan) y se elige la de más fechas libres. Las fechas ocupadas quedan como semanas libres de ese espacio. Si ninguna aula domina a las demás en fechas libres, el análisis ya no es exhaustivo y un fallo se informa como `Interrumpida`, nunca como `SinSolucion`.
2. **Comprobaciones previas con cotas válidas:** cantidad frente a espacios disponibles, tipos sin candidatos, cobertura que supera la cantidad, cobertura que obliga a más bloques de un tipo del que permiten las proporciones, franjas insuficientes para las asignaturas con cobertura y complejidad inalcanzable. Cada una produce `SinSolucion` con sus campos.
3. **Bloques distintos.** Los bloques son intercambiables por (tipo, complejidad), así que se busca, por asignatura y categoría, cuántos bloques distintos usar con una búsqueda en profundidad que maximiza el total (primera preferencia). Se poda con cotas de proporciones, cobertura, complejidad y franjas necesarias.
4. **Repeticiones.** Las imparticiones restantes se reparten como repeticiones de los bloques elegidos, de modo que se cumplan las proporciones exactas y el promedio de complejidad quede en el nivel pedido (lo más cerca posible del valor nominal 1, 2 o 3). Si una combinación de bloques no puede completarse, se descarta; si se agotan todas, la imposibilidad queda comprobada.
5. **Plantilla y fechas.** Se asignan franjas a asignaturas (en proporción a sus imparticiones, sin repetir día dentro de una asignatura cuando es posible), se reparten las fechas uniformemente en el semestre y los bloques de cada asignatura se ordenan en tramos consecutivos según el orden de los candidatos. Un bloque nunca se repite dos veces en la misma fecha.
6. **Estabilidad.** Búsqueda local: cambiar un bloque usado por otro no usado de la misma categoría y mover repeticiones entre bloques, aceptando solo mejoras en cambios de tipo por espacio semanal.

## Límites conocidos

- Con ocupación casi total de los espacios y reparto muy desigual entre categorías, el reparto de repeticiones por capacidad puede no encontrar solución aunque exista; en ese caso se informa `Interrumpida`, no `SinSolucion`.
- Una asignatura con dos franjas el mismo día se admite, pero el análisis de esa combinación no es exhaustivo.
- Las preferencias no se prueban contra un óptimo global salvo en el caso demostrable indicado arriba.
- La capacidad del aula no se usa como límite (§7.4 de las reglas).

## Mediciones

Entorno: contenedor Linux x64, .NET 10, compilación Release, un solo hilo, sin base de datos (solo el generador). Semestre del 07-09-2026 al 29-01-2027 (21 semanas). Cinco semillas por fila; datos aleatorios de tipo y complejidad; seis aulas libres; proporciones 50/40/10, complejidad media. Tiempos del generador (mediana y máximo de las cinco ejecuciones). Todas las programaciones se verificaron con `ValidadorProgramacion` (0 incumplimientos).

| Asignaturas | Candidatos | Franjas | Imparticiones | Cobertura | Resueltas | Mediana | Máximo | Nodos |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 3 | 45 | 6 | 60 | 50 % | 5/5 | 12 ms | 77 ms | 1 023 |
| 5 | 150 | 10 | 120 | 50 % | 5/5 | 16 ms | 29 ms | 1 948 |
| 6 | 198 | 12 | 150 | 40 % | 5/5 | 13 ms | 32 ms | 3 898 |
| 8 | 200 | 16 | 200 | 40 % | 5/5 | 28 ms | 35 ms | 3 252 |
| 10 | 200 | 20 | 300 | 40 % | 5/5 | 50 ms | 71 ms | 12 577 |
| 10 | 200 | 25 | 450 | 30 % | 5/5 | 83 ms | 152 ms | 13 799 |
| 12 | 204 | 30 | 500 | 30 % | 5/5 | 71 ms | 99 ms | 5 330 |
| 10 | 200 | 25 | 500 | 30 % | 5/5 | 99 ms | 148 ms | 7 413 |

Los dos últimos volúmenes usan más del 90 % de los espacios semanales disponibles (500 de 525 y 500 de 630). Los volúmenes máximos del contrato (30 franjas, 200 candidatos, 1000 imparticiones) quedan por encima de lo medido; el límite técnico existe para que esos casos terminen con `503` en lugar de bloquear la solicitud.

Además, 1 500 casos aleatorios pequeños (1–4 asignaturas, 1–5 franjas, criterios arbitrarios) dieron 337 programaciones, todas válidas según el validador independiente; el resto fueron imposibilidades comprobadas o, en 34 casos, `Interrumpida`. Esta prueba, con 250 casos y semilla fija, forma parte de `GeneradorSemestralTests`, junto con una prueba de volumen representativo (8 asignaturas, 200 candidatos, 16 franjas, 200 imparticiones, menos de 5 s).

## Cómo repetir la medición

Las pruebas de `Timeblock.Domain.Tests/Horarios/GeneradorSemestralTests.cs` incluyen el volumen representativo. Para una tabla como la anterior basta una aplicación de consola que construya solicitudes con `SolicitudGeneracion`, llame a `GeneradorSemestral.Generar` y verifique el resultado con `ValidadorProgramacion.VerificarGeneracion`.
