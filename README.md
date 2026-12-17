# Timeblock

Aplicación web para gestionar, generar y revisar horarios docentes, registrar asistencia y consultar reportes académicos.

El backend utiliza ASP.NET Core y PostgreSQL; el frontend, React y TypeScript. ClickHouse almacena datos históricos para los reportes analíticos.

## Requisitos

- .NET SDK 10.
- Node.js 24.21.0 y pnpm 12.10.1 (versiones en `.nvmrc` y `frontend/package.json`).
- Docker y Docker Compose.

## Inicio local

Los comandos se ejecutan desde la raíz del repositorio, salvo indicación contraria.

### 1. Bases de datos

```bash
cp .env.example .env
docker compose up -d
docker compose ps
```

En PowerShell, usa `Copy-Item .env.example .env` para crear el archivo. Puedes cambiar sus valores antes de iniciar los servicios. PostgreSQL escucha por defecto en `localhost:5432` y ClickHouse en `localhost:8123` (HTTP) y `localhost:9000` (protocolo nativo). Docker conserva los datos en volúmenes.

### 2. Configurar y migrar PostgreSQL

La API no carga el `.env` de Compose. Configura la conexión con los valores de ese archivo mediante User Secrets, sin guardar contraseñas en el repositorio:

```bash
dotnet user-secrets set "ConnectionStrings:Timeblock" "Host=localhost;Port=5432;Database=<POSTGRES_DB>;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>" --project backend/src/Timeblock.Api/Timeblock.Api.csproj
dotnet tool restore
dotnet ef database update --project backend/src/Timeblock.Infrastructure/Timeblock.Infrastructure.csproj --startup-project backend/src/Timeblock.Api/Timeblock.Api.csproj
```

Sustituye los valores entre `<...>` y el puerto si lo cambiaste en `.env`.

### 3. Crear la cuenta administradora

Con la base migrada, ejecuta en Bash:

```bash
export TIMEBLOCK_ADMIN_USUARIO="admin"
read -r -s -p "Contraseña inicial: " TIMEBLOCK_ADMIN_CONTRASENA
export TIMEBLOCK_ADMIN_CONTRASENA
dotnet run --project backend/src/Timeblock.Api/Timeblock.Api.csproj --launch-profile http -- admin-inicializar
unset TIMEBLOCK_ADMIN_USUARIO TIMEBLOCK_ADMIN_CONTRASENA
```

El comando no cambia la cuenta si ya existe. Para recuperar su acceso, proporciona `TIMEBLOCK_ADMIN_CONTRASENA` del mismo modo y ejecuta el comando con `admin-recuperar` en lugar de `admin-inicializar`.

### 4. Iniciar la aplicación

En una terminal, inicia la API:

```bash
dotnet run --project backend/src/Timeblock.Api/Timeblock.Api.csproj --launch-profile http
```

En otra terminal, inicia el frontend:

```bash
cd frontend
pnpm install --frozen-lockfile
pnpm run dev
```

- Aplicación: <http://localhost:5173>.
- API: <http://localhost:5131>.
- OpenAPI en desarrollo: <http://localhost:5131/openapi/v1.json>.

El frontend usa `http://localhost:5131` por defecto; cambia `VITE_API_URL` si la API está en otra dirección. Los orígenes permitidos en desarrollo se configuran en `Cors:AllowedOrigins` de `backend/src/Timeblock.Api/appsettings.Development.json`.

Para detener las bases sin borrar sus datos, ejecuta `docker compose down`.

## Pruebas

### Backend

```bash
dotnet test backend/Timeblock.sln
```

Las pruebas que usan PostgreSQL se omiten si no se define `TIMEBLOCK_TEST_CONNECTION`. Para ejecutarlas, crea una **base de pruebas independiente**, apunta la variable a ella y aplica las migraciones:

```bash
export TIMEBLOCK_TEST_CONNECTION="Host=localhost;Port=5432;Database=<BASE_DE_PRUEBAS>;Username=<USUARIO>;Password=<CONTRASEÑA>"
ConnectionStrings__Timeblock="$TIMEBLOCK_TEST_CONNECTION" dotnet ef database update --project backend/src/Timeblock.Infrastructure/Timeblock.Infrastructure.csproj --startup-project backend/src/Timeblock.Api/Timeblock.Api.csproj
dotnet test backend/Timeblock.sln
```

En Linux, si las pruebas de API fallan por el límite de observadores `inotify`, ejecuta `DOTNET_USE_POLLING_FILE_WATCHER=1 dotnet test backend/Timeblock.sln`.

### Frontend

Desde `frontend/`:

```bash
pnpm run lint
pnpm run format:check
pnpm run test:run
pnpm run build
```

## Analítica y datos de demostración

La sincronización hacia ClickHouse está desactivada por defecto. El esquema se inicializa al crear un volumen nuevo; para configurarlo en un volumen existente, ejecuta `bash scripts/clickhouse/apply-model.sh`. La configuración, el modelo y las pruebas de integración se describen en [Modelo analítico](docs/analitica/modelo-almacen-clickhouse.md).

Para cargar y recorrer datos de ejemplo con cuentas por perfil, consulta la [demostración integral](docs/demos/demo-m6.md). Usa una base de demostración independiente.

## Organización y documentación

```text
backend/    API, aplicación, dominio, infraestructura y pruebas .NET
frontend/   Interfaz React y pruebas
docs/       Contratos, arquitectura, diseño y evaluaciones
scripts/    Herramientas para demostración, analítica y mantenimiento
```

- [Índice de documentación](docs/README.md)
- [Arquitectura](docs/arquitectura.md)
- [Contrato y endpoints de la API](docs/api/contrato-api.md)
- [Diseño de la base de datos](docs/Dise%C3%B1o%20de%20la%20Base%20de%20Datos.pdf)
- [Evaluaciones](docs/evaluaciones/)
