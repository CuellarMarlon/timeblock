using Timeblock.Application.Analitica;

namespace Timeblock.Application.Tests.Analitica;

public sealed class SincronizacionAnaliticaServiceTests
{
    private static RegistroAsistenciaOcupacion Fila(int numero) => new(
        Guid.Parse($"00000000-0000-0000-0000-{numero:D12}"),
        Guid.Parse($"10000000-0000-0000-0000-{numero:D12}"),
        Guid.Parse($"20000000-0000-0000-0000-{numero:D12}"),
        Guid.Parse($"30000000-0000-0000-0000-{numero:D12}"),
        Guid.Parse($"40000000-0000-0000-0000-{numero:D12}"),
        new DateOnly(2026, 9, numero),
        new DateOnly(2026, 9, 1),
        new DateOnly(2026, 12, 31),
        Guid.Parse($"50000000-0000-0000-0000-{numero:D12}"),
        "Edificio A", 30, 480, 570, "teoria", "medio",
        2, 1, 0, 0, 0, 1);

    [Fact]
    public async Task Sincronizar_EnvíaLotesCompletaEstadoYLimpiaSoloTrasCargaCompleta()
    {
        var fuente = new FuenteFalsa([Fila(1), Fila(2), Fila(3)]);
        var almacen = new AlmacenFalso();
        var estado = new EstadoFalso();
        var servicio = Crear(fuente, almacen, estado, tamanoLote: 2);

        ResultadoSincronizacionAnalitica resultado =
            (await servicio.SincronizarAsync(CancellationToken.None))!;

        Assert.Equal(new ResultadoSincronizacionAnalitica(1, 3), resultado);
        Assert.Equal([2, 1], almacen.TamanosLotes);
        Assert.Equal(1, almacen.Publicaciones);
        Assert.Equal((1L, 3L), estado.UltimoExito);
        Assert.Null(estado.UltimoError);
        Assert.Equal(3, almacen.FilasPublicadas.Count);
        Assert.All(almacen.FilasPublicadas.Values, fila => Assert.Equal(1, fila.VersionSnapshot));
    }

    [Fact]
    public async Task Reprocesar_MismoOrigenNoDuplicaFilasYAvanzaVersion()
    {
        RegistroAsistenciaOcupacion[] filas = [Fila(4), Fila(5)];
        var fuente = new FuenteFalsa(filas);
        var almacen = new AlmacenFalso();
        var estado = new EstadoFalso();
        var servicio = Crear(fuente, almacen, estado, tamanoLote: 10);

        await servicio.SincronizarAsync(CancellationToken.None);
        await servicio.SincronizarAsync(CancellationToken.None);

        Assert.Equal(2, almacen.FilasPublicadas.Count);
        Assert.All(almacen.FilasPublicadas.Values, fila => Assert.Equal(2, fila.VersionSnapshot));
        Assert.Equal(2, almacen.Publicaciones);
        Assert.Equal((2L, 2L), estado.UltimoExito);
    }

    [Fact]
    public async Task FalloDeLote_RegistraErrorNoLimpiaYUnReintentoCompletaLaFoto()
    {
        RegistroAsistenciaOcupacion[] filas = [Fila(6), Fila(7), Fila(8)];
        var fuente = new FuenteFalsa(filas);
        var almacen = new AlmacenFalso { FallarEnLlamadaInsercion = 2 };
        var estado = new EstadoFalso();
        var servicio = Crear(fuente, almacen, estado, tamanoLote: 1);

        await Assert.ThrowsAsync<IOException>(() => servicio.SincronizarAsync(CancellationToken.None));

        Assert.Empty(almacen.FilasPublicadas);
        Assert.Equal(0, almacen.Publicaciones);
        Assert.NotNull(estado.UltimoError);
        Assert.Null(estado.UltimoExito);

        almacen.FallarEnLlamadaInsercion = null;
        ResultadoSincronizacionAnalitica reintentado =
            (await servicio.SincronizarAsync(CancellationToken.None))!;

        Assert.Equal(new ResultadoSincronizacionAnalitica(2, 3), reintentado);
        Assert.Equal(3, almacen.FilasPublicadas.Count);
        Assert.All(almacen.FilasPublicadas.Values, fila => Assert.Equal(2, fila.VersionSnapshot));
        Assert.Equal(1, almacen.Publicaciones);
        Assert.Null(estado.UltimoError);
        Assert.Equal((2L, 3L), estado.UltimoExito);
    }

    [Fact]
    public async Task SiOtraInstanciaTieneElBloqueo_NoLeeNiEscribe()
    {
        var fuente = new FuenteFalsa([Fila(9)]);
        var almacen = new AlmacenFalso();
        var estado = new EstadoFalso { Ocupado = true };
        var servicio = Crear(fuente, almacen, estado, tamanoLote: 10);

        Assert.Null(await servicio.SincronizarAsync(CancellationToken.None));
        Assert.Equal(0, fuente.Lecturas);
        Assert.Empty(almacen.FilasPublicadas);
    }

    [Fact]
    public async Task FalloAlPublicar_DejaVisibleLaFotoAnteriorYElReintentoLaReemplaza()
    {
        var fuente = new FuenteFalsa([Fila(10), Fila(11)]);
        var almacen = new AlmacenFalso();
        var estado = new EstadoFalso();
        var servicio = Crear(fuente, almacen, estado, tamanoLote: 10);
        await servicio.SincronizarAsync(CancellationToken.None);
        var snapshotAnterior = almacen.FilasPublicadas.ToDictionary(par => par.Key, par => par.Value);
        almacen.FallarPublicacion = true;

        await Assert.ThrowsAsync<IOException>(() => servicio.SincronizarAsync(CancellationToken.None));

        Assert.Equal(snapshotAnterior.Count, almacen.FilasPublicadas.Count);
        foreach (var (clave, fila) in snapshotAnterior)
            Assert.Equal(fila, almacen.FilasPublicadas[clave]);
        Assert.Equal("IOException: ClickHouse no intercambió la tabla vigente.", estado.UltimoError);
        Assert.Equal((1L, 2L), estado.UltimoExito);

        almacen.FallarPublicacion = false;
        await servicio.SincronizarAsync(CancellationToken.None);
        Assert.Equal(2, almacen.FilasPublicadas.Count);
        Assert.All(almacen.FilasPublicadas.Values, fila => Assert.Equal(3, fila.VersionSnapshot));
        Assert.Equal((3L, 2L), estado.UltimoExito);
        Assert.Null(estado.UltimoError);
    }

    private static SincronizacionAnaliticaService Crear(
        IFuenteAnalitica fuente, IAlmacenAnalitico almacen,
        IEstadoSincronizacionAnalitica estado, int tamanoLote) =>
        new(fuente, almacen, estado, new OpcionesSincronizacionAnalitica { FilasPorLote = tamanoLote });

    private sealed class FuenteFalsa(IReadOnlyList<RegistroAsistenciaOcupacion> filas) : IFuenteAnalitica
    {
        public int Lecturas { get; private set; }
        public int? FallarDespuesDeFilas { get; set; }

        public async IAsyncEnumerable<RegistroAsistenciaOcupacion> LeerImparticionesAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            Lecturas++;
            int entregadas = 0;
            foreach (RegistroAsistenciaOcupacion fila in filas)
            {
                ct.ThrowIfCancellationRequested();
                if (FallarDespuesDeFilas == entregadas) throw new IOException("Fallo de lectura de PostgreSQL.");
                entregadas++;
                yield return fila;
                await Task.Yield();
            }
            if (FallarDespuesDeFilas == entregadas) throw new IOException("Fallo de lectura de PostgreSQL.");
        }
    }

    private sealed class AlmacenFalso : IAlmacenAnalitico
    {
        private int _llamadasInsercion;
        private Dictionary<(Guid Horario, Guid Bloque, DateOnly Fecha), RegistroAsistenciaOcupacion> _staging = [];
        public int? FallarEnLlamadaInsercion { get; set; }
        public bool FallarPublicacion { get; set; }
        public List<int> TamanosLotes { get; } = [];
        public int Publicaciones { get; private set; }
        public Dictionary<(Guid Horario, Guid Bloque, DateOnly Fecha), RegistroAsistenciaOcupacion> FilasPublicadas { get; private set; } = [];

        public Task PrepararCargaAsync(CancellationToken ct)
        {
            _staging = [];
            return Task.CompletedTask;
        }

        public Task InsertarAsync(IReadOnlyList<RegistroAsistenciaOcupacion> lote, CancellationToken ct)
        {
            _llamadasInsercion++;
            if (FallarEnLlamadaInsercion == _llamadasInsercion)
                throw new IOException("ClickHouse no aceptó el lote.");
            TamanosLotes.Add(lote.Count);
            foreach (RegistroAsistenciaOcupacion fila in lote)
                _staging[(fila.IdHorario, fila.IdBloque, fila.Fecha)] = fila;
            return Task.CompletedTask;
        }

        public Task PublicarCargaAsync(CancellationToken ct)
        {
            if (FallarPublicacion) throw new IOException("ClickHouse no intercambió la tabla vigente.");
            FilasPublicadas = _staging;
            _staging = [];
            Publicaciones++;
            return Task.CompletedTask;
        }
    }

    private sealed class EstadoFalso : IEstadoSincronizacionAnalitica
    {
        private long _version;
        public bool Ocupado { get; set; }
        public string? UltimoError { get; private set; }
        public (long Version, long Filas)? UltimoExito { get; private set; }

        public Task<long?> IntentarIniciarAsync(CancellationToken ct) =>
            Task.FromResult<long?>(Ocupado ? null : ++_version);

        public Task CompletarAsync(long version, long filas, CancellationToken ct)
        { UltimoExito = (version, filas); UltimoError = null; return Task.CompletedTask; }

        public Task FallarAsync(long version, string error, CancellationToken ct)
        { UltimoError = error; return Task.CompletedTask; }

        public Task LiberarAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
