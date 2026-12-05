# Medición de disponibilidad (#93)

## Entorno y alcance

- Medición realizada el 4 de diciembre de 2026 en Linux 7.0.0-44 x86_64.
- Intel Core i7-4510U, 2 núcleos y 4 hilos, 7,2 GiB de memoria.
- .NET SDK 10.0.401, runtime 10.0.12, PostgreSQL 18.6 en Docker local.
- Datos: 201 aulas del mismo edificio, dos horarios, una impartición completa
  que ocupa un aula y una asociación sin programación completa.
- Cliente HTTP en memoria (`TestServer`), API con autenticación de sesión real,
  caché de aplicación y PostgreSQL real. No incluye red ni navegador.

## Carga y resultados

La prueba `PermisosPostgreSqlTests.Permisos_RealesRespetanIdentidadProgramaYFiltrosAntesDePaginar`
realizó 100 solicitudes al endpoint de aulas en lotes de 10 concurrentes por
escenario. La medición comienza antes de enviar la petición y termina tras leer
la respuesta. En frío se usan fechas distintas para provocar fallos de caché;
en caliente se reutiliza una consulta previamente cargada. Se consultó la
primera página de 20 aulas, filtrada por edificio.

| Escenario | Mediana | Percentil 95 | Máximo |
| --- | ---: | ---: | ---: |
| Sin coincidencia en caché | 94,8 ms | 250,0 ms | 265,6 ms |
| Con coincidencia en caché | 53,1 ms | 107,2 ms | 112,9 ms |

En esta carga y entorno, todas las peticiones quedaron por debajo de un segundo.
No es una garantía para producción: el conjunto solo contiene una impartición
completa y no mide transporte real de red, grandes volúmenes ni varias
instancias. Debe repetirse con datos representativos antes de extrapolar RNF01.

## Reproducir

Usar una base de pruebas PostgreSQL independiente y ejecutar desde `backend/`:

```bash
DOTNET_USE_POLLING_FILE_WATCHER=1 dotnet test tests/Timeblock.Api.Tests \
  --filter FullyQualifiedName~Permisos_RealesRespetanIdentidadProgramaYFiltrosAntesDePaginar \
  --logger "console;verbosity=detailed"
```

La variable `TIMEBLOCK_TEST_CONNECTION` debe apuntar a la base de pruebas. El
ensayo crea un esquema temporal y lo elimina al finalizar. Los resultados se
imprimen como `DISPONIBILIDAD HTTP`; varían según la carga de la máquina.

La prueba de infraestructura `Disponibilidad_MideConsultasConcurrentesConYSinCache`
ofrece una medición complementaria del repositorio sin transporte HTTP.
