# Limpieza de horarios de prueba

`limpiar-horarios-prueba.sql` prepara la limpieza acordada para M6-10: retirar horarios de prueba (por ejemplo, los creados con el armado manual de M4) y sus asociaciones en `BLOQUE_EN_HORARIO`, **conservando los datos maestros** (personas, autorizaciones, programas, asignaturas, bloques y aulas).

- **No se ejecuta automáticamente** ni como parte de una migración o de las pruebas.
- **No decide qué es de prueba:** se le pasan los identificadores de los horarios ya identificados como tales. No debe usarse sobre datos que no estén identificados como de prueba.
- Por defecto **simula** (muestra qué borraría y hace `ROLLBACK`); solo borra con `-v confirmar=si`.
- Si algún horario tiene datos dependientes que impidan borrarlo, la transacción falla completa y no se borra nada.

Para listar candidatos (sin borrar), por ejemplo los horarios sin criterios de generación, que son los del armado manual de M4:

```sql
SELECT "idHorario", "periodoAcademico", "fechaCreacion"
FROM "HORARIO" WHERE "cantTotalBloques" IS NULL ORDER BY "fechaCreacion";
```

Que un horario no tenga criterios de generación **no prueba** que sea de prueba: confírmalo antes de pasar sus identificadores.
