using System.Diagnostics;
using Timeblock.Domain.Bloques;

namespace Timeblock.Domain.Horarios;

/// <summary>
/// Genera la programación fija de un semestre (reglas §2 de M6): una plantilla
/// semanal de asignatura, día, hora y aula, con bloques variables por fecha.
/// </summary>
/// <remarks>
/// El algoritmo trabaja en dos niveles.
/// <list type="number">
/// <item>
/// <b>Cantidades.</b> Cada bloque ocupa una categoría (tipo × complejidad).
/// Se decide cuántos bloques distintos de cada categoría usa cada asignatura
/// (<c>u</c>) con una búsqueda en profundidad que maximiza el total de bloques
/// distintos (primera preferencia) y se poda con cotas válidas: proporciones,
/// cobertura y complejidad. Después se reparten las repeticiones restantes
/// hasta completar la cantidad pedida, con la complejidad dentro del nivel
/// solicitado. Si se agotan todas las combinaciones de <c>u</c> sin que
/// ninguna pueda completarse, la imposibilidad queda comprobada.
/// </item>
/// <item>
/// <b>Plantilla y fechas.</b> Se asignan franjas a asignaturas, se eligen las
/// fechas de cada una repartidas en el semestre y se ordenan los bloques de
/// cada asignatura en tramos consecutivos (orden estricto). Una búsqueda local
/// reduce los cambios de tipo de actividad en cada espacio semanal (segunda
/// preferencia).
/// </item>
/// </list>
/// Un resultado <see cref="ResultadoGeneracion.SinSolucion"/> solo se produce
/// cuando el análisis fue exhaustivo. Si se alcanza un límite técnico o hay un
/// caso que el análisis no cubre por completo, el resultado es
/// <see cref="ResultadoGeneracion.Interrumpida"/>.
/// </remarks>
public static class GeneradorSemestral
{
    public static ResultadoGeneracion Generar(SolicitudGeneracion solicitud)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(solicitud.Periodo);
        ArgumentNullException.ThrowIfNull(solicitud.Franjas);
        ArgumentNullException.ThrowIfNull(solicitud.CandidatosOrdenados);
        ArgumentNullException.ThrowIfNull(solicitud.Parametros);
        ArgumentNullException.ThrowIfNull(solicitud.Aulas);
        ArgumentNullException.ThrowIfNull(solicitud.Ocupaciones);
        ArgumentNullException.ThrowIfNull(solicitud.Limites);
        return new Busqueda(solicitud).Ejecutar();
    }

    private const int Categorias = 9;

    private static int Categoria(TipoActividad tipo, NivelComplejidad nivel) =>
        (((int)tipo) - 1) * 3 + ((int)nivel - 1);

    private static int TipoDe(int categoria) => categoria / 3;

    private static int ComplejidadDe(int categoria) => categoria % 3 + 1;

    private sealed class Asignatura
    {
        public Guid Id;
        public readonly List<BloqueContenido> Bloques = [];
        public readonly List<int>[] PorCategoria = Enumerable.Range(0, Categorias).Select(_ => new List<int>()).ToArray();
        public int Requeridos;
        public int Disponibles(int categoria) => PorCategoria[categoria].Count;
    }

    private sealed class Franja
    {
        public int Indice;
        public required FranjaSemanal Datos;
        public Guid AulaId;
        public required List<DateOnly> Fechas;
    }

    private readonly record struct Variable(int Asignatura, int Categoria, int Disponibles);

    private readonly record struct Hueco(DateOnly Fecha, TimeOnly Inicio, TimeOnly Fin, int Franja);

    private sealed class Busqueda
    {
        private readonly SolicitudGeneracion _s;
        private readonly int _n;
        private readonly int[] _porTipo = new int[3];
        private readonly Stopwatch _reloj = Stopwatch.StartNew();
        private readonly List<Asignatura> _asignaturas = [];
        private readonly List<Franja> _franjas = [];
        private Variable[] _vars = [];
        private int[] _restoMismaAsignatura = [];
        private int[,] _restoPorTipo = new int[0, 3];
        private bool[,] _restoTiene = new bool[0, Categorias];
        private int _sumaMin;
        private int _sumaMax;
        private int _sumaObjetivo;

        private long _nodos;
        private bool _limite;
        private bool _aulaAmbigua;
        private bool _fallaRealizacion;
        private int _hojas;
        private int _ubGlobal;

        // Estado de la búsqueda en profundidad.
        private int[] _u = [];
        private readonly int[] _ut = new int[3];
        private int[] _sumaAsig = [];
        private readonly int[,] _positivos = new int[3, 3];
        private int _sumaComplejidadU;
        private int _objetivoActual;
        private List<Franja>[]? _repartoPropuesto;
        private int _franjasNecesarias;
        private int _capacidadMaximaFranja;

        private (List<ClaseGenerada> Clases, PreferenciaGeneracion Preferencia)? _mejor;
        private bool _optimo;
        private bool _detener;
        private bool _truncado;
        private int _hojasTrasMejor;

        // Máximo de combinaciones completas evaluadas, y de las evaluadas después de
        // encontrar una programación válida (solo sirven para mejorar la estabilidad).
        private const int MaximoHojas = 200;
        private const int MaximoHojasTrasMejor = 24;

        public Busqueda(SolicitudGeneracion solicitud)
        {
            _s = solicitud;
            _n = solicitud.Parametros.CantidadImparticiones;
        }

        private int _desdeUltimoReloj;

        /// <summary>Cuenta un nodo y comprueba los límites técnicos (el reloj cada 128 nodos).</summary>
        private bool Tick()
        {
            _nodos++;
            if (_nodos > _s.Limites.MaximoNodos) _limite = true;
            else if (++_desdeUltimoReloj >= 128)
            {
                _desdeUltimoReloj = 0;
                if (_reloj.Elapsed > _s.Limites.DuracionMaxima) _limite = true;
            }
            return !_limite;
        }

        public ResultadoGeneracion Ejecutar()
        {
            var distribucion = _s.Parametros.Distribucion();
            foreach (TipoActividad tipo in Enum.GetValues<TipoActividad>())
            {
                _porTipo[(int)tipo - 1] = distribucion[tipo];
            }

            PrepararAsignaturas();
            ResultadoGeneracion.SinSolucion? imposible = PrepararFranjas() ?? Preflight();
            if (imposible is not null) return imposible;

            PrepararVariables();
            _u = new int[_vars.Length];
            _sumaAsig = new int[_asignaturas.Count];
            _objetivoActual = 0;
            _franjasNecesarias = _asignaturas.Count(a => a.Requeridos > 0);
            Explorar(0);

            if (_mejor is { } mejor)
            {
                return new ResultadoGeneracion.Generado(mejor.Clases, mejor.Preferencia, _optimo, _nodos);
            }
            if (_limite || _truncado)
            {
                return new ResultadoGeneracion.Interrumpida(
                    "La búsqueda alcanzó su límite técnico antes de encontrar una programación ni comprobar que no exista.", _nodos);
            }
            if (_fallaRealizacion || _aulaAmbigua)
            {
                return new ResultadoGeneracion.Interrumpida(
                    "No se encontró una programación y el análisis no cubre por completo la distribución de franjas y aulas; no se puede afirmar que no exista.", _nodos);
            }
            return new ResultadoGeneracion.SinSolucion(
                "Ninguna combinación de bloques cumple a la vez la cantidad, las proporciones, la cobertura y la complejidad.",
                ["cantidadImparticiones", "proporciones", "coberturaMinima", "nivelComplejidad", "bloqueIds"]);
        }

        // ------------------------------------------------------------------
        // Preparación
        // ------------------------------------------------------------------

        private void PrepararAsignaturas()
        {
            var porId = new Dictionary<Guid, Asignatura>();
            foreach (BloqueContenido bloque in _s.CandidatosOrdenados)
            {
                if (!porId.TryGetValue(bloque.AsignaturaId, out Asignatura? asignatura))
                {
                    asignatura = new Asignatura { Id = bloque.AsignaturaId };
                    porId[bloque.AsignaturaId] = asignatura;
                    _asignaturas.Add(asignatura);
                }
                asignatura.PorCategoria[Categoria(bloque.TipoActividad, bloque.NivelComplejidad)].Add(asignatura.Bloques.Count);
                asignatura.Bloques.Add(bloque);
            }
            foreach (Asignatura asignatura in _asignaturas)
            {
                asignatura.Requeridos = _s.Parametros.CoberturaMinima(asignatura.Bloques.Count);
            }
        }

        /// <summary>
        /// Elige el aula de cada franja. Las aulas son intercambiables salvo por
        /// su ocupación en otros horarios, así que basta la que tenga libres
        /// todas las fechas que cualquier otra tenga libres; si ninguna domina
        /// a las demás, el análisis ya no es exhaustivo.
        /// </summary>
        private ResultadoGeneracion.SinSolucion? PrepararFranjas()
        {
            var ocupadas = _s.Ocupaciones
                .GroupBy(o => (o.AulaId, o.Fecha))
                .ToDictionary(g => g.Key, g => g.ToArray());
            Guid[] aulas = _s.Aulas.Distinct().Order().ToArray();
            int indice = 0;

            foreach (FranjaSemanal franja in _s.Franjas)
            {
                var fechasDelDia = new List<DateOnly>();
                for (DateOnly d = _s.Periodo.Inicio; d <= _s.Periodo.Fin; d = d.AddDays(1))
                {
                    if (d.DayOfWeek == franja.Dia) fechasDelDia.Add(d);
                }

                List<(Guid Aula, List<DateOnly> Libres)> opciones = [];
                foreach (Guid aula in aulas)
                {
                    List<DateOnly> libres = fechasDelDia.Where(fecha =>
                        !ocupadas.TryGetValue((aula, fecha), out ImparticionOcupada[]? otras) ||
                        !otras.Any(o => o.HoraInicio < franja.HoraFin && franja.HoraInicio < o.HoraFin)).ToList();
                    if (libres.Count > 0) opciones.Add((aula, libres));
                }
                if (opciones.Count == 0) continue;

                // Mayor cantidad de fechas libres; en empate, el aula de menor identificador.
                (Guid Aula, List<DateOnly> Libres) elegida = opciones
                    .OrderByDescending(o => o.Libres.Count).ThenBy(o => o.Aula).First();
                var conjunto = elegida.Libres.ToHashSet();
                if (opciones.Any(o => o.Aula != elegida.Aula && !o.Libres.All(conjunto.Contains))) _aulaAmbigua = true;

                _franjas.Add(new Franja { Indice = indice++, Datos = franja, AulaId = elegida.Aula, Fechas = elegida.Libres });
            }

            if (_franjas.Count == 0)
            {
                return new ResultadoGeneracion.SinSolucion(
                    "Ninguna franja tiene un aula disponible en alguna fecha del período.", ["franjas"]);
            }
            return null;
        }

        private int[] TotalDisponiblePorTipo()
        {
            var total = new int[3];
            foreach (Asignatura asignatura in _asignaturas)
                for (int k = 0; k < Categorias; k++) total[TipoDe(k)] += asignatura.Disponibles(k);
            return total;
        }

        private ResultadoGeneracion.SinSolucion? Preflight()
        {
            int capacidad = _franjas.Sum(f => f.Fechas.Count);
            if (_n > capacidad)
            {
                return new ResultadoGeneracion.SinSolucion(
                    $"La cantidad solicitada ({_n}) supera los {capacidad} espacios disponibles en las franjas y fechas indicadas.",
                    ["cantidadImparticiones", "franjas"]);
            }

            _capacidadMaximaFranja = _franjas.Max(f => f.Fechas.Count);
            if (_asignaturas.Count(a => a.Requeridos > 0) > _franjas.Count)
            {
                return new ResultadoGeneracion.SinSolucion(
                    $"Cada asignatura con cobertura mínima necesita al menos una franja y solo hay {_franjas.Count} con aula disponible.",
                    ["franjas", "coberturaMinima"]);
            }

            int[] disponibles = TotalDisponiblePorTipo();
            for (int t = 0; t < 3; t++)
            {
                if (_porTipo[t] > 0 && disponibles[t] == 0)
                {
                    return new ResultadoGeneracion.SinSolucion(
                        "Hay imparticiones solicitadas de un tipo de actividad para el que no hay bloques candidatos.",
                        ["proporciones", "bloqueIds"]);
                }
            }

            if (_asignaturas.Sum(a => a.Requeridos) > _n)
            {
                return new ResultadoGeneracion.SinSolucion(
                    "La cobertura mínima exige más bloques distintos que imparticiones solicitadas.",
                    ["coberturaMinima", "cantidadImparticiones"]);
            }

            for (int t = 0; t < 3; t++)
            {
                int forzados = _asignaturas.Sum(a =>
                    Math.Max(0, a.Requeridos - Enumerable.Range(0, Categorias).Where(k => TipoDe(k) != t).Sum(a.Disponibles)));
                if (forzados > _porTipo[t])
                {
                    return new ResultadoGeneracion.SinSolucion(
                        "La cobertura mínima obliga a usar más bloques de un tipo de actividad que los que permiten las proporciones.",
                        ["coberturaMinima", "proporciones"]);
                }
            }

            // Rango de la suma de complejidades admitido por el nivel solicitado.
            switch (_s.Parametros.Complejidad)
            {
                case NivelComplejidad.Bajo:
                    _sumaMin = _n;
                    _sumaMax = (3 * _n - 1) / 2;
                    break;
                case NivelComplejidad.Medio:
                    _sumaMin = (3 * _n + 1) / 2;
                    _sumaMax = (5 * _n - 1) / 2;
                    break;
                default:
                    _sumaMin = (5 * _n + 1) / 2;
                    _sumaMax = 3 * _n;
                    break;
            }
            _sumaObjetivo = (int)_s.Parametros.Complejidad * _n;

            int minimo = 0, maximo = 0;
            for (int t = 0; t < 3; t++)
            {
                if (_porTipo[t] == 0) continue;
                IEnumerable<int> niveles = Enumerable.Range(0, Categorias).Where(k => TipoDe(k) == t &&
                    _asignaturas.Any(a => a.Disponibles(k) > 0)).Select(ComplejidadDe);
                minimo += _porTipo[t] * niveles.Min();
                maximo += _porTipo[t] * niveles.Max();
            }
            if (maximo < _sumaMin || minimo > _sumaMax)
            {
                return new ResultadoGeneracion.SinSolucion(
                    "Los bloques candidatos no permiten alcanzar el nivel de complejidad solicitado con las proporciones indicadas.",
                    ["nivelComplejidad", "bloqueIds", "proporciones"]);
            }

            _ubGlobal = Enumerable.Range(0, 3).Sum(t => Math.Min(_porTipo[t], disponibles[t]));
            return null;
        }

        private void PrepararVariables()
        {
            var vars = new List<Variable>();
            // Por categoría y luego por asignatura: así las cotas de complejidad y
            // de proporciones se ajustan pronto.
            for (int k = 0; k < Categorias; k++)
                for (int a = 0; a < _asignaturas.Count; a++)
                    if (_asignaturas[a].Disponibles(k) > 0)
                        vars.Add(new Variable(a, k, _asignaturas[a].Disponibles(k)));
            _vars = vars.ToArray();

            _restoMismaAsignatura = new int[_vars.Length];
            var acumulado = new int[_asignaturas.Count];
            for (int v = _vars.Length - 1; v >= 0; v--)
            {
                _restoMismaAsignatura[v] = acumulado[_vars[v].Asignatura];
                acumulado[_vars[v].Asignatura] += _vars[v].Disponibles;
            }

            _restoPorTipo = new int[_vars.Length + 1, 3];
            _restoTiene = new bool[_vars.Length + 1, Categorias];
            for (int v = _vars.Length - 1; v >= 0; v--)
            {
                for (int t = 0; t < 3; t++) _restoPorTipo[v, t] = _restoPorTipo[v + 1, t];
                for (int k = 0; k < Categorias; k++) _restoTiene[v, k] = _restoTiene[v + 1, k];
                _restoPorTipo[v, TipoDe(_vars[v].Categoria)] += _vars[v].Disponibles;
                _restoTiene[v, _vars[v].Categoria] = true;
            }
        }

        // ------------------------------------------------------------------
        // Nivel 1: bloques distintos por asignatura y categoría
        // ------------------------------------------------------------------

        private int CotaRestante(int desde)
        {
            int total = 0;
            for (int t = 0; t < 3; t++) total += Math.Min(_porTipo[t] - _ut[t], _restoPorTipo[desde, t]);
            return total;
        }

        /// <summary>
        /// Comprueba con cotas si la suma de complejidades puede caer todavía
        /// en el rango admitido: las unidades de cada tipo aún sin decidir
        /// tendrán una complejidad de las ya elegidas o de las que quedan.
        /// </summary>
        private bool ComplejidadPosible(int siguiente)
        {
            int minimo = _sumaComplejidadU, maximo = _sumaComplejidadU;
            for (int t = 0; t < 3; t++)
            {
                int pendientes = _porTipo[t] - _ut[t];
                if (pendientes == 0) continue;
                int menor = int.MaxValue, mayor = 0;
                for (int c = 1; c <= 3; c++)
                {
                    if (_positivos[t, c - 1] > 0 || _restoTiene[siguiente, t * 3 + c - 1])
                    {
                        menor = Math.Min(menor, c);
                        mayor = Math.Max(mayor, c);
                    }
                }
                if (mayor == 0) return false;
                minimo += pendientes * menor;
                maximo += pendientes * mayor;
            }
            return maximo >= _sumaMin && minimo <= _sumaMax;
        }

        /// <summary>Franjas mínimas que necesita una asignatura para dar al menos sus bloques distintos.</summary>
        private int FranjasDe(int asignatura)
        {
            int sesiones = _sumaAsig[asignatura];
            if (sesiones == 0) return _asignaturas[asignatura].Requeridos > 0 ? 1 : 0;
            return (sesiones + _capacidadMaximaFranja - 1) / _capacidadMaximaFranja;
        }

        private void Explorar(int v)
        {
            if (_detener || !Tick()) return;
            if (v == _vars.Length)
            {
                Hoja();
                return;
            }

            Variable variable = _vars[v];
            int tipo = TipoDe(variable.Categoria);
            int nivel = ComplejidadDe(variable.Categoria);
            int maximo = Math.Min(variable.Disponibles, _porTipo[tipo] - _ut[tipo]);
            int faltan = _asignaturas[variable.Asignatura].Requeridos - _sumaAsig[variable.Asignatura] - _restoMismaAsignatura[v];
            int minimo = Math.Max(0, faltan);

            for (int valor = maximo; valor >= minimo; valor--)
            {
                _u[v] = valor;
                int franjasAntes = FranjasDe(variable.Asignatura);
                _ut[tipo] += valor;
                _sumaAsig[variable.Asignatura] += valor;
                int deltaFranjas = FranjasDe(variable.Asignatura) - franjasAntes;
                _franjasNecesarias += deltaFranjas;
                _positivos[tipo, nivel - 1] += valor > 0 ? 1 : 0;
                _sumaComplejidadU += valor * nivel;
                _objetivoActual += valor;

                bool prometedor = _franjasNecesarias <= _franjas.Count && ComplejidadPosible(v + 1);
                if (prometedor)
                {
                    int cota = _objetivoActual + CotaRestante(v + 1);
                    // Con una solución ya encontrada solo interesan las que la igualan o mejoran.
                    prometedor = _mejor is null || cota >= _mejor.Value.Preferencia.BloquesDistintos;
                }
                if (prometedor) Explorar(v + 1);

                _objetivoActual -= valor;
                _sumaComplejidadU -= valor * nivel;
                _positivos[tipo, nivel - 1] -= valor > 0 ? 1 : 0;
                _sumaAsig[variable.Asignatura] -= valor;
                _franjasNecesarias -= deltaFranjas;
                _ut[tipo] -= valor;
                if (_detener || _limite) return;
            }
        }

        // ------------------------------------------------------------------
        // Nivel 2: repeticiones, franjas, fechas y estabilidad
        // ------------------------------------------------------------------

        private void Hoja()
        {
            if (_hojas >= MaximoHojas || _hojasTrasMejor >= MaximoHojasTrasMejor)
            {
                _detener = true;
                _truncado = true;
                return;
            }

            var u = new int[_asignaturas.Count][];
            for (int a = 0; a < u.Length; a++) u[a] = new int[Categorias];
            for (int v = 0; v < _vars.Length; v++) u[_vars[v].Asignatura][_vars[v].Categoria] = _u[v];

            // Si no hay un reparto de repeticiones, la combinación no puede completarse.
            if (RepartirExtras(u, out _, modo: 0) is null) return;
            _hojas++;
            if (_mejor is not null) _hojasTrasMejor++;

            List<ClaseGenerada>? clases = null;
            int cambios = 0;
            bool realizada = false;
            // Primero se reparten las franjas y las repeticiones según la capacidad de cada
            // asignatura (evita búsquedas de franjas sin salida); si no sirve, se equilibran las
            // sesiones por asignatura y, por último, se concentran en los bloques con más variedad.
            foreach (int modo in new[] { 2, 0, 1 })
            {
                int[]? sumas = RepartirExtras(u, out int[][]? x, modo);
                if (sumas is null) continue;
                if (TryRealizar(u, x!, sumas, out clases, out cambios)) { realizada = true; break; }
                if (_limite) return;
            }
            if (!realizada)
            {
                _fallaRealizacion = true;
                return;
            }

            var preferencia = new PreferenciaGeneracion(_objetivoActual, cambios);
            if (_mejor is null || preferencia.CompareTo(_mejor.Value.Preferencia) > 0)
            {
                _mejor = (clases!, preferencia);
            }
            if (preferencia.BloquesDistintos == _ubGlobal && preferencia.CambiosDeTipo == 0)
            {
                _optimo = true;
                _detener = true;
            }
        }

        /// <summary>
        /// Completa la cantidad solicitada repartiendo las repeticiones entre
        /// los bloques ya elegidos de modo que se cumplan las proporciones y la
        /// complejidad. Devuelve las sesiones por asignatura, o nulo si no es posible.
        /// </summary>
        private int[]? RepartirExtras(int[][] u, out int[][]? x, int modo)
        {
            x = null;
            int[] extras = new int[3];
            var niveles = new bool[3, 3];
            for (int t = 0; t < 3; t++) extras[t] = _porTipo[t] - _ut[t];
            for (int a = 0; a < u.Length; a++)
                for (int k = 0; k < Categorias; k++)
                    if (u[a][k] > 0) niveles[TipoDe(k), ComplejidadDe(k) - 1] = true;

            // Progresiones aritméticas de sumas alcanzables por tipo.
            var inicio = new int[3];
            var paso = new int[3];
            var cuenta = new int[3];
            var cs = new int[3][];
            for (int t = 0; t < 3; t++)
            {
                int e = extras[t];
                cs[t] = Enumerable.Range(1, 3).Where(c => niveles[t, c - 1]).ToArray();
                if (e == 0) { inicio[t] = 0; paso[t] = 1; cuenta[t] = 1; continue; }
                switch (cs[t].Length)
                {
                    case 0: return null;
                    case 1: inicio[t] = e * cs[t][0]; paso[t] = 1; cuenta[t] = 1; break;
                    case 2: inicio[t] = e * cs[t][0]; paso[t] = cs[t][1] - cs[t][0]; cuenta[t] = e + 1; break;
                    default: inicio[t] = e; paso[t] = 1; cuenta[t] = 2 * e + 1; break;
                }
            }

            int baseU = _sumaComplejidadU;
            int objetivo = _sumaObjetivo - baseU;
            int bajo = _sumaMin - baseU, alto = _sumaMax - baseU;
            int[]? mejor = null;
            long mejorDistancia = long.MaxValue;
            for (int i0 = 0; i0 < cuenta[0]; i0++)
            {
                int s0 = inicio[0] + i0 * paso[0];
                for (int i1 = 0; i1 < cuenta[1]; i1++)
                {
                    int s1 = inicio[1] + i1 * paso[1];
                    int deseado = Math.Clamp(objetivo - s0 - s1, bajo - s0 - s1, alto - s0 - s1);
                    int i2 = cuenta[2] == 1 ? 0 : Math.Clamp((int)Math.Round((deseado - inicio[2]) / (double)paso[2]), 0, cuenta[2] - 1);
                    for (int i = Math.Max(0, i2 - 1); i <= Math.Min(cuenta[2] - 1, i2 + 1); i++)
                    {
                        int s2 = inicio[2] + i * paso[2];
                        int total = s0 + s1 + s2;
                        if (total < bajo || total > alto) continue;
                        long distancia = Math.Abs((long)total - objetivo);
                        if (distancia < mejorDistancia)
                        {
                            mejorDistancia = distancia;
                            mejor = [s0, s1, s2];
                        }
                    }
                }
            }
            if (mejor is null) return null;

            // Repeticiones por categoría.
            var repeticiones = new int[Categorias];
            for (int t = 0; t < 3; t++)
            {
                int e = extras[t], suma = mejor[t];
                if (e == 0) continue;
                int[] c = cs[t];
                if (c.Length == 1) repeticiones[t * 3 + c[0] - 1] = e;
                else if (c.Length == 2)
                {
                    int j = (suma - e * c[0]) / (c[1] - c[0]);
                    repeticiones[t * 3 + c[1] - 1] = j;
                    repeticiones[t * 3 + c[0] - 1] = e - j;
                }
                else
                {
                    int r = suma - e;
                    int e3 = Math.Max(0, r - e), e2 = r - 2 * e3, e1 = e - e2 - e3;
                    repeticiones[t * 3] = e1;
                    repeticiones[t * 3 + 1] = e2;
                    repeticiones[t * 3 + 2] = e3;
                }
            }

            x = new int[u.Length][];
            var sesiones = new int[u.Length];
            for (int a = 0; a < u.Length; a++)
            {
                x[a] = (int[])u[a].Clone();
                sesiones[a] = u[a].Sum();
            }

            _repartoPropuesto = null;
            int[]? holgura = null;
            if (modo == 2)
            {
                // Franjas primero: cada asignatura recibe las que necesita para su parte de las imparticiones.
                (List<Franja>[] franjas, int[] capacidad)? propuesta = ProponerFranjas(sesiones);
                if (propuesta is null) return null;
                _repartoPropuesto = propuesta.Value.franjas;
                holgura = propuesta.Value.capacidad.Select((c, a) => c - sesiones[a]).ToArray();
                if (holgura.Any(h => h < 0)) { _repartoPropuesto = null; return null; }
            }

            // Las categorías con menos asignaturas posibles se reparten primero.
            foreach (int k in Enumerable.Range(0, Categorias).OrderBy(c => u.Count(fila => fila[c] > 0)).ThenBy(c => c))
            {
                for (int unidad = 0; unidad < repeticiones[k]; unidad++)
                {
                    int destino = -1;
                    for (int a = 0; a < u.Length; a++)
                    {
                        if (u[a][k] == 0) continue;
                        if (modo == 2 && holgura![a] <= 0) continue;
                        if (destino < 0 || modo switch
                            {
                                0 => sesiones[a] < sesiones[destino],
                                2 => holgura![a] > holgura[destino],
                                _ => u[a][k] > u[destino][k],
                            })
                            destino = a;
                    }
                    if (destino < 0) { _repartoPropuesto = null; return null; }
                    x[destino][k]++;
                    sesiones[destino]++;
                    if (holgura is not null) holgura[destino]--;
                }
            }
            return sesiones;
        }

        private bool TryRealizar(int[][] u, int[][] x, int[] sesiones, out List<ClaseGenerada>? clases, out int cambios)
        {
            clases = null;
            cambios = 0;
            List<Franja>[]? reparto = _repartoPropuesto ?? Repartir(sesiones);
            _repartoPropuesto = null;
            if (reparto is null) return false;

            var todas = new List<ClaseGenerada>();
            for (int a = 0; a < _asignaturas.Count; a++)
            {
                if (sesiones[a] == 0) continue;
                (List<ClaseGenerada> Clases, int Cambios)? resultado = ConstruirAsignatura(a, x[a], u[a], reparto[a]);
                if (resultado is null) return false;
                todas.AddRange(resultado.Value.Clases);
                cambios += resultado.Value.Cambios;
            }
            clases = todas.OrderBy(c => c.Fecha).ThenBy(c => c.HoraInicio).ToList();
            return true;
        }

        /// <summary>
        /// Reparte las franjas entre las asignaturas con sesiones en proporción a esas sesiones
        /// y devuelve también la capacidad (fechas) que suma cada una.
        /// </summary>
        private (List<Franja>[] Franjas, int[] Capacidad)? ProponerFranjas(int[] minimas)
        {
            int total = minimas.Sum();
            var asignadas = new List<Franja>[minimas.Length];
            var capacidad = new int[minimas.Length];
            for (int a = 0; a < asignadas.Length; a++) asignadas[a] = [];
            if (total == 0) return (asignadas, capacidad);

            double[] objetivo = minimas.Select(m => (double)_n * m / total).ToArray();
            foreach (Franja franja in _franjas.OrderByDescending(f => f.Fechas.Count).ThenBy(f => f.Indice))
            {
                int destino = -1;
                // Primera pasada: sin repetir día de la semana dentro de una asignatura; si con eso
                // nadie necesita capacidad, segunda pasada permitiéndolo.
                for (int pasada = 0; pasada < 2; pasada++)
                {
                    destino = -1;
                    for (int a = 0; a < asignadas.Length; a++)
                    {
                        if (minimas[a] == 0) continue;
                        if (pasada == 0 && asignadas[a].Any(f => f.Datos.Dia == franja.Datos.Dia)) continue;
                        if (destino < 0 || objetivo[a] - capacidad[a] > objetivo[destino] - capacidad[destino]) destino = a;
                    }
                    if (destino >= 0 && objetivo[destino] - capacidad[destino] > 0) break;
                }
                if (destino < 0 || objetivo[destino] - capacidad[destino] <= 0) continue;
                asignadas[destino].Add(franja);
                capacidad[destino] += franja.Fechas.Count;
            }
            for (int a = 0; a < minimas.Length; a++)
                if (capacidad[a] < minimas[a]) return null;
            return (asignadas, capacidad);
        }

        /// <summary>Asigna franjas a asignaturas para cubrir las sesiones de cada una.</summary>
        private List<Franja>[]? Repartir(int[] sesiones)
        {
            Franja[] orden = _franjas.OrderByDescending(f => f.Fechas.Count).ThenBy(f => f.Indice).ToArray();
            int[] sufijo = new int[orden.Length + 1];
            for (int i = orden.Length - 1; i >= 0; i--) sufijo[i] = sufijo[i + 1] + orden[i].Fechas.Count;

            foreach (bool evitarMismoDia in new[] { true, false })
            {
                var restante = (int[])sesiones.Clone();
                var asignadas = new List<Franja>[sesiones.Length];
                for (int a = 0; a < asignadas.Length; a++) asignadas[a] = [];
                long visitados = 0;

                bool Buscar(int i)
                {
                    int pendiente = restante.Sum(r => Math.Max(0, r));
                    if (pendiente == 0) return true;
                    if (i == orden.Length || sufijo[i] < pendiente || ++visitados > 20_000 || !Tick()) return false;

                    Franja franja = orden[i];
                    foreach (int a in Enumerable.Range(0, restante.Length)
                                 .Where(a => restante[a] > 0)
                                 .OrderByDescending(a => restante[a]).ThenBy(a => a))
                    {
                        if (evitarMismoDia && asignadas[a].Any(f => f.Datos.Dia == franja.Datos.Dia)) continue;
                        asignadas[a].Add(franja);
                        restante[a] -= franja.Fechas.Count;
                        if (Buscar(i + 1)) return true;
                        restante[a] += franja.Fechas.Count;
                        asignadas[a].RemoveAt(asignadas[a].Count - 1);
                    }
                    return sufijo[i + 1] >= pendiente && Buscar(i + 1);
                }

                if (Buscar(0)) return asignadas;
            }
            return null;
        }

        private (List<ClaseGenerada> Clases, int Cambios)? ConstruirAsignatura(
            int indice, int[] x, int[] u, List<Franja> franjas)
        {
            Asignatura asignatura = _asignaturas[indice];
            Hueco[] huecos = franjas
                .SelectMany(f => f.Fechas.Select(d => new Hueco(d, f.Datos.HoraInicio, f.Datos.HoraFin, f.Indice)))
                .OrderBy(h => h.Fecha).ThenBy(h => h.Inicio).ToArray();
            Dictionary<int, Franja> franjaPorIndice = franjas.ToDictionary(f => f.Indice);

            var elegidos = new List<int>[Categorias];
            var repeticiones = new int[Categorias][];
            for (int k = 0; k < Categorias; k++)
            {
                elegidos[k] = asignatura.PorCategoria[k].Take(u[k]).ToList();
                repeticiones[k] = new int[u[k]];
                for (int i = 0; i < u[k]; i++) repeticiones[k][i] = x[k] / u[k] + (i < x[k] % u[k] ? 1 : 0);
            }

            (List<ClaseGenerada> Clases, int Cambios)? Evaluar()
            {
                Tick();
                var tramos = new List<(int Bloque, int Veces)>();
                for (int k = 0; k < Categorias; k++)
                    for (int i = 0; i < elegidos[k].Count; i++) tramos.Add((elegidos[k][i], repeticiones[k][i]));
                tramos.Sort((p, q) => p.Bloque.CompareTo(q.Bloque));

                int total = tramos.Sum(t => t.Veces);
                var tramoDeSesion = new int[total];
                int cursor = 0;
                for (int t = 0; t < tramos.Count; t++)
                    for (int i = 0; i < tramos[t].Veces; i++) tramoDeSesion[cursor++] = t;

                int[]? posiciones = RepartirFechas(huecos, tramoDeSesion);
                if (posiciones is null) return null;

                var clases = new List<ClaseGenerada>(total);
                var ultimoTipo = new Dictionary<int, TipoActividad>();
                int cambios = 0;
                for (int i = 0; i < total; i++)
                {
                    Hueco hueco = huecos[posiciones[i]];
                    BloqueContenido bloque = asignatura.Bloques[tramos[tramoDeSesion[i]].Bloque];
                    Franja franja = franjaPorIndice[hueco.Franja];
                    clases.Add(new ClaseGenerada(bloque.Id, hueco.Fecha, hueco.Inicio, hueco.Fin, franja.AulaId));
                    if (ultimoTipo.TryGetValue(hueco.Franja, out TipoActividad anterior) && anterior != bloque.TipoActividad) cambios++;
                    ultimoTipo[hueco.Franja] = bloque.TipoActividad;
                }
                return (clases, cambios);
            }

            (List<ClaseGenerada> Clases, int Cambios)? actual = Evaluar();
            if (actual is null) return null;

            // Búsqueda local: cambiar el bloque usado por otro de la misma
            // categoría o mover una repetición a otro bloque de la categoría.
            bool mejoro = true;
            while (mejoro && actual.Value.Cambios > 0 && !_limite)
            {
                mejoro = false;
                for (int k = 0; k < Categorias && !mejoro && !_limite; k++)
                {
                    List<int> libres = asignatura.PorCategoria[k].Where(b => !elegidos[k].Contains(b)).ToList();
                    for (int i = 0; i < elegidos[k].Count && !mejoro; i++)
                    {
                        foreach (int candidato in libres)
                        {
                            int original = elegidos[k][i];
                            elegidos[k][i] = candidato;
                            var prueba = Evaluar();
                            if (prueba is not null && prueba.Value.Cambios < actual.Value.Cambios)
                            {
                                actual = prueba;
                                mejoro = true;
                                break;
                            }
                            elegidos[k][i] = original;
                            if (!Tick()) break;
                        }
                    }
                    for (int i = 0; i < repeticiones[k].Length && !mejoro && !_limite; i++)
                    {
                        if (repeticiones[k][i] <= 1) continue;
                        for (int j = 0; j < repeticiones[k].Length && !mejoro; j++)
                        {
                            if (i == j) continue;
                            repeticiones[k][i]--;
                            repeticiones[k][j]++;
                            var prueba = Evaluar();
                            if (prueba is not null && prueba.Value.Cambios < actual.Value.Cambios)
                            {
                                actual = prueba;
                                mejoro = true;
                            }
                            else
                            {
                                repeticiones[k][i]++;
                                repeticiones[k][j]--;
                            }
                            if (!Tick()) break;
                        }
                    }
                }
            }
            return actual;
        }

        /// <summary>
        /// Elige un hueco por sesión, en orden cronológico, repartidos en el
        /// semestre. Las sesiones de un mismo tramo (un bloque) deben caer en
        /// fechas distintas: la clave del horario no admite el mismo bloque dos
        /// veces en una fecha.
        /// </summary>
        private static int[]? RepartirFechas(Hueco[] huecos, int[] tramoDeSesion)
        {
            int s = tramoDeSesion.Length, l = huecos.Length;
            if (s == 0) return [];
            if (s > l) return null;

            var temprano = new int[s];
            int previo = -1;
            for (int i = 0; i < s; i++)
            {
                int j = previo + 1;
                if (i > 0 && tramoDeSesion[i] == tramoDeSesion[i - 1])
                    while (j < l && huecos[j].Fecha <= huecos[temprano[i - 1]].Fecha) j++;
                if (j >= l) return null;
                temprano[i] = previo = j;
            }

            var tardio = new int[s];
            int siguiente = l;
            for (int i = s - 1; i >= 0; i--)
            {
                int j = siguiente - 1;
                if (i < s - 1 && tramoDeSesion[i] == tramoDeSesion[i + 1])
                    while (j >= 0 && huecos[j].Fecha >= huecos[tardio[i + 1]].Fecha) j--;
                if (j < 0) return null;
                tardio[i] = siguiente = j;
            }

            var elegidas = new int[s];
            previo = -1;
            for (int i = 0; i < s; i++)
            {
                int minimo = previo + 1;
                if (i > 0 && tramoDeSesion[i] == tramoDeSesion[i - 1])
                    while (minimo < l && huecos[minimo].Fecha <= huecos[elegidas[i - 1]].Fecha) minimo++;
                int deseado = (int)((2L * i + 1) * l / (2L * s));
                int j = Math.Min(Math.Max(minimo, deseado), tardio[i]);
                if (j < minimo) return null;
                elegidas[i] = previo = j;
            }
            return elegidas;
        }
    }
}
