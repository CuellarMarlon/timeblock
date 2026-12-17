import { useCallback, useMemo, useState, type FormEvent } from "react";
import { BarChart3, Download, SlidersHorizontal, X } from "lucide-react";
import {
  listarReporte,
  obtenerGraficosReporte,
  TIPOS_REPORTE,
  type FiltrosReporte,
  type TipoReporte,
  type OrdenReporte,
  type GraficoReporte,
  obtenerReporteAsistencia,
  type ReporteAsistencia,
} from "../../api/reportes";
import type { FilaReporte } from "../../api/reportes";
import { useApiQuery } from "../../api/useApiQuery";
import { exportarReportePdf } from "../../api/exportaciones";
import { listarPersonas } from "../../api/persons";
import { listarAsignaturas } from "../../api/program";
import { listarHorarios } from "../../api/horarios";
import { puedeConsultarReportes } from "../permisosExportaciones";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { ErrorMessage } from "../components/ErrorMessage";
import { BuscadorSelect, type OpcionBuscable } from "../components/BuscadorSelect";
import { useSesionActual } from "../useSesionActual";
import { buscarProgramas } from "./matriculaBusquedas";
import "./ReportesPage.css";

const PAGE_SIZE = 20;

function buscarCoordinadores(texto: string, pageSize: number, signal: AbortSignal) {
  return listarPersonas(
    { nombre: texto || undefined, tipoPerfil: "coordinador", page: 1, pageSize },
    signal,
  );
}

function buscarAsignaturas(texto: string, pageSize: number, signal: AbortSignal) {
  return listarAsignaturas({ nombre: texto || undefined, page: 1, pageSize }, signal);
}

const REPORTES: { id: TipoReporte; titulo: string; descripcion: string }[] = [
  {
    id: "horarios-generados",
    titulo: "Horarios generados",
    descripcion: "Distribución de horarios según su estado y complejidad.",
  },
  {
    id: "bloques-mas-impartidos",
    titulo: "Bloques más impartidos",
    descripcion: "Bloques con mayor cantidad de imparticiones registradas.",
  },
  {
    id: "horarios-validados",
    titulo: "Horarios validados",
    descripcion: "Seguimiento de las validaciones realizadas.",
  },
  {
    id: "comparacion-programas",
    titulo: "Comparación de programas",
    descripcion: "Comparativa de imparticiones y complejidad entre programas.",
  },
  {
    id: "asistencia-desempeno",
    titulo: "Asistencia y desempeño",
    descripcion:
      "Desempeño, correlación, bloques con mayor inasistencia y comparación de solicitantes.",
  },
];

const FILTROS_INICIALES: FiltrosReporte = {};
const COLUMNAS: Record<TipoReporte, string[]> = {
  "horarios-generados": [
    "programaNombre",
    "creadorNombre",
    "fechaCreacion",
    "periodoAcademico",
    "estado",
    "parametros.cantidadImparticiones",
    "parametros.proporciones.teoria",
    "parametros.proporciones.practica",
    "parametros.proporciones.laboratorio",
    "parametros.coberturaMinima",
    "parametros.nivelComplejidad",
  ],
  "bloques-mas-impartidos": [
    "descripcion",
    "asignaturaNombre",
    "tipoActividad",
    "nivelComplejidad",
    "imparticiones",
  ],
  "horarios-validados": ["programaNombre", "fechaValidacion", "observaciones"],
  "comparacion-programas": [
    "programaNombre",
    "horariosConsiderados",
    "imparticiones",
    "proporciones.teoria",
    "proporciones.practica",
    "proporciones.laboratorio",
    "complejidadPromedio",
    "nivelComplejidad",
    "equilibrio.horariosEnEquilibrio",
    "equilibrio.equilibrado",
  ],
  "asistencia-desempeno": [],
};
const REPORTES_SIN_PAGINACION = new Set<TipoReporte>([
  "bloques-mas-impartidos",
  "comparacion-programas",
  "asistencia-desempeno",
]);

export function ReportesPage() {
  const sesion = useSesionActual();
  const [reporte, setReporte] = useState<TipoReporte>(TIPOS_REPORTE[0]);
  const [filtros, setFiltros] = useState<FiltrosReporte>(FILTROS_INICIALES);
  const [aplicado, setAplicado] = useState(false);
  const [borrador, setBorrador] = useState({
    programaId: "",
    coordinadorId: "",
    asignaturaId: "",
    periodoAcademico: "",
    desde: "",
    hasta: "",
    estado: "",
    complejidad: "",
    tipoActividad: "",
    horarioId: "",
    limite: "10",
  });
  const [page, setPage] = useState(1);
  const [orden, setOrden] = useState<OrdenReporte>({});
  const [exportando, setExportando] = useState(false);
  const [errorExportacion, setErrorExportacion] = useState("");
  const [errorFiltros, setErrorFiltros] = useState("");
  const [programasComparados, setProgramasComparados] = useState<OpcionBuscable[]>([]);

  const load = useCallback(
    (signal: AbortSignal) =>
      aplicado && reporte !== "asistencia-desempeno"
        ? listarReporte(reporte, { ...filtros, ...orden, page, pageSize: PAGE_SIZE }, signal)
        : Promise.resolve({ items: [], page: 1, pageSize: PAGE_SIZE, totalItems: 0 }),
    [reporte, filtros, orden, page, aplicado],
  );
  const resultado = useApiQuery(load);
  const loadGraficos = useCallback(
    (signal: AbortSignal) =>
      aplicado && reporte !== "asistencia-desempeno"
        ? obtenerGraficosReporte(reporte, filtros, signal)
        : Promise.resolve({ graficos: [] }),
    [reporte, filtros, aplicado],
  );
  const resultadoGraficos = useApiQuery(loadGraficos);
  const loadAsistencia = useCallback(
    (signal: AbortSignal) => {
      if (!aplicado || reporte !== "asistencia-desempeno") return Promise.resolve(null);
      return obtenerReporteAsistencia(
        {
          programaId: String(filtros.programaId ?? ""),
          periodoAcademico:
            typeof filtros.periodoAcademico === "string" ? filtros.periodoAcademico : undefined,
          horarioId: typeof filtros.horarioId === "string" ? filtros.horarioId : undefined,
          desde: typeof filtros.desde === "string" ? filtros.desde : undefined,
          hasta: typeof filtros.hasta === "string" ? filtros.hasta : undefined,
        },
        signal,
      );
    },
    [aplicado, reporte, filtros],
  );
  const resultadoAsistencia = useApiQuery(loadAsistencia);
  const descripcion = useMemo(
    () => REPORTES.find((item) => item.id === reporte)?.descripcion ?? "",
    [reporte],
  );

  function aplicarFiltros(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const ids = programasComparados.map((programa) => programa.id);
    if (reporte === "comparacion-programas" && ids.length < 2) {
      setErrorFiltros("Indica al menos dos programas distintos.");
      return;
    }
    setErrorFiltros("");
    const nuevos: FiltrosReporte =
      reporte === "comparacion-programas"
        ? {
            programaIds: ids,
            periodoAcademico: borrador.periodoAcademico || undefined,
          }
        : reporte === "asistencia-desempeno"
          ? {
              programaId: borrador.programaId,
              periodoAcademico: borrador.periodoAcademico || undefined,
              horarioId: borrador.horarioId || undefined,
              desde: borrador.desde || undefined,
              hasta: borrador.hasta || undefined,
            }
          : reporte === "horarios-validados"
            ? {
                coordinadorId: borrador.coordinadorId,
                programaId: borrador.programaId || undefined,
                desde: borrador.desde || undefined,
                hasta: borrador.hasta || undefined,
              }
            : reporte === "bloques-mas-impartidos"
              ? {
                  programaId: borrador.programaId,
                  periodoAcademico: borrador.periodoAcademico || undefined,
                  complejidad: borrador.complejidad || undefined,
                  asignaturaId: borrador.asignaturaId || undefined,
                  limite: Number(borrador.limite),
                }
              : {
                  programaId: borrador.programaId,
                  periodoAcademico: borrador.periodoAcademico || undefined,
                  estado: borrador.estado || undefined,
                };
    setFiltros(nuevos);
    setAplicado(true);
    setPage(1);
  }

  function cambiarOrden(columna: string) {
    setOrden((actual) => ({
      ordenarPor: columna,
      direccion: actual.ordenarPor === columna && actual.direccion === "asc" ? "desc" : "asc",
    }));
    setPage(1);
  }

  function cambiarReporte(valor: TipoReporte) {
    setReporte(valor);
    setAplicado(false);
    setErrorFiltros("");
    setProgramasComparados([]);
    setFiltros(FILTROS_INICIALES);
    setOrden({});
    setBorrador({
      programaId: "",
      coordinadorId: "",
      asignaturaId: "",
      periodoAcademico: "",
      desde: "",
      hasta: "",
      estado: "",
      complejidad: "",
      tipoActividad: "",
      horarioId: "",
      limite: "10",
    });
    setPage(1);
  }

  const columnas = COLUMNAS[reporte];

  async function descargarReporte(soloPagina: boolean) {
    setExportando(true);
    setErrorExportacion("");
    try {
      const archivo = await exportarReportePdf(reporte, {
        ...filtros,
        ...orden,
        incluirGraficos: true,
        ...(soloPagina ? { page, pageSize: PAGE_SIZE } : {}),
      });
      const url = URL.createObjectURL(archivo.blob);
      const enlace = document.createElement("a");
      enlace.href = url;
      enlace.download = archivo.nombre;
      document.body.appendChild(enlace);
      enlace.click();
      enlace.remove();
      URL.revokeObjectURL(url);
    } catch (error) {
      setErrorExportacion(error instanceof Error ? error.message : "No se pudo generar el PDF.");
    } finally {
      setExportando(false);
    }
  }

  if (sesion.status === "success" && !puedeConsultarReportes(sesion.data.rol)) {
    return (
      <section className="module">
        <h1>Reportes</h1>
        <p className="reportes-denegado">Tu perfil no tiene acceso a los reportes académicos.</p>
      </section>
    );
  }

  return (
    <section className="module reportes-page">
      <header className="page-header reportes-header">
        <span className="reportes-header-icon">
          <BarChart3 size={24} aria-hidden="true" />
        </span>
        <div>
          <p className="reportes-eyebrow">ANÁLISIS ACADÉMICO</p>
          <h1>Reportes</h1>
          <p>Consulta los indicadores de horarios y actividad docente.</p>
        </div>
      </header>

      <div className="reportes-selector" role="tablist" aria-label="Tipo de reporte">
        {REPORTES.map((item, index) => (
          <button
            key={item.id}
            type="button"
            role="tab"
            id={`reporte-tab-${item.id}`}
            aria-controls="reporte-panel"
            aria-selected={reporte === item.id}
            tabIndex={reporte === item.id ? 0 : -1}
            className={reporte === item.id ? "reportes-tab reportes-tab--active" : "reportes-tab"}
            onClick={() => cambiarReporte(item.id)}
            onKeyDown={(event) => {
              let siguiente: number;
              if (event.key === "ArrowRight") siguiente = (index + 1) % REPORTES.length;
              else if (event.key === "ArrowLeft")
                siguiente = (index - 1 + REPORTES.length) % REPORTES.length;
              else if (event.key === "Home") siguiente = 0;
              else if (event.key === "End") siguiente = REPORTES.length - 1;
              else return;
              event.preventDefault();
              cambiarReporte(REPORTES[siguiente].id);
              event.currentTarget.parentElement
                ?.querySelectorAll<HTMLButtonElement>('[role="tab"]')
                [siguiente]?.focus();
            }}
          >
            <span className="reportes-tab-index">0{index + 1}</span>
            <span>{item.titulo}</span>
          </button>
        ))}
      </div>

      <div
        className="reportes-panel"
        role="tabpanel"
        id="reporte-panel"
        aria-labelledby={`reporte-tab-${reporte}`}
      >
        <div className="reportes-intro">
          <div>
            <h2>{REPORTES.find((item) => item.id === reporte)?.titulo}</h2>
            <p>{descripcion}</p>
          </div>
        </div>

        <form
          className="reportes-filtros"
          aria-label="Filtros del reporte"
          onSubmit={aplicarFiltros}
        >
          <div className="reportes-filtros-heading">
            <div>
              <h3>
                <SlidersHorizontal size={18} aria-hidden="true" /> Filtros de consulta
              </h3>
              <p>Los cambios se reflejan al aplicar los filtros.</p>
            </div>
            <button className="btn btn-primary" type="submit">
              Aplicar filtros
            </button>
          </div>
          <div className="reportes-filtros-grid">
            {reporte !== "comparacion-programas" && (
              <BuscadorSelect
                label="Programa"
                searchLabel="Buscar programa"
                placeholder={
                  reporte === "horarios-validados"
                    ? "Todos los programas"
                    : "Selecciona un programa"
                }
                buscar={buscarProgramas}
                allowInactive
                value={borrador.programaId}
                onChange={(programaId) => setBorrador((v) => ({ ...v, programaId, horarioId: "" }))}
                required={reporte !== "horarios-validados"}
              />
            )}
            {reporte === "comparacion-programas" && (
              <div className="reportes-programas">
                <BuscadorSelect
                  label="Añadir programa a la comparación"
                  searchLabel="Buscar programa para comparar"
                  placeholder="Selecciona un programa"
                  buscar={buscarProgramas}
                  value=""
                  onChange={() => {}}
                  onOptionChange={(opcion) => {
                    if (opcion)
                      setProgramasComparados((actuales) =>
                        actuales.some((programa) => programa.id === opcion.id)
                          ? actuales
                          : [...actuales, opcion],
                      );
                  }}
                  allowInactive
                />
                <p>Selecciona al menos dos programas.</p>
                {programasComparados.length > 0 && (
                  <ul className="reportes-programas-lista" aria-label="Programas seleccionados">
                    {programasComparados.map((programa) => (
                      <li key={programa.id}>
                        {programa.nombre}
                        {programa.activo === false ? " (inactivo)" : ""}
                        <button
                          type="button"
                          className="btn-icon"
                          aria-label={`Quitar ${programa.nombre}`}
                          onClick={() =>
                            setProgramasComparados((actuales) =>
                              actuales.filter((item) => item.id !== programa.id),
                            )
                          }
                        >
                          <X size={16} aria-hidden="true" />
                        </button>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            )}
            {reporte === "horarios-validados" && (
              <BuscadorSelect
                label="Coordinador"
                searchLabel="Buscar coordinador"
                placeholder="Selecciona un coordinador"
                buscar={buscarCoordinadores}
                required
                allowInactive
                value={borrador.coordinadorId}
                onChange={(coordinadorId) => setBorrador((v) => ({ ...v, coordinadorId }))}
              />
            )}
            {reporte === "asistencia-desempeno" && (
              <>
                <SelectorHorarioReporte
                  key={borrador.programaId}
                  programaId={borrador.programaId}
                  value={borrador.horarioId}
                  onChange={(horarioId) => setBorrador((v) => ({ ...v, horarioId }))}
                />
                <label>
                  Desde
                  <input
                    type="date"
                    value={borrador.desde}
                    onChange={(e) => setBorrador((v) => ({ ...v, desde: e.target.value }))}
                  />
                </label>
                <label>
                  Hasta
                  <input
                    type="date"
                    value={borrador.hasta}
                    onChange={(e) => setBorrador((v) => ({ ...v, hasta: e.target.value }))}
                  />
                </label>
              </>
            )}
            {reporte !== "horarios-validados" && (
              <label>
                Período académico
                <input
                  placeholder="DD-MM-AAAA - DD-MM-AAAA"
                  value={borrador.periodoAcademico}
                  onChange={(e) => setBorrador((v) => ({ ...v, periodoAcademico: e.target.value }))}
                />
              </label>
            )}
            {reporte === "horarios-validados" && (
              <>
                <label>
                  Desde
                  <input
                    type="date"
                    value={borrador.desde}
                    onChange={(e) => setBorrador((v) => ({ ...v, desde: e.target.value }))}
                  />
                </label>
                <label>
                  Hasta
                  <input
                    type="date"
                    value={borrador.hasta}
                    onChange={(e) => setBorrador((v) => ({ ...v, hasta: e.target.value }))}
                  />
                </label>
              </>
            )}
            {reporte === "horarios-generados" && (
              <label>
                Estado
                <select
                  value={borrador.estado}
                  onChange={(e) => setBorrador((v) => ({ ...v, estado: e.target.value }))}
                >
                  <option value="">Cualquier estado</option>
                  <option value="generado">Generado</option>
                  <option value="pendienteValidacion">Pendiente de validación</option>
                  <option value="validado">Validado</option>
                  <option value="enRevision">En revisión</option>
                  <option value="aprobado">Aprobado</option>
                  <option value="requiereRegeneracion">Requiere regeneración</option>
                  <option value="rechazado">Rechazado</option>
                  <option value="cancelado">Cancelado</option>
                </select>
              </label>
            )}
            {reporte === "bloques-mas-impartidos" && (
              <>
                <label>
                  Complejidad
                  <select
                    value={borrador.complejidad}
                    onChange={(e) => setBorrador((v) => ({ ...v, complejidad: e.target.value }))}
                  >
                    <option value="">Todas</option>
                    <option value="bajo">Bajo</option>
                    <option value="medio">Medio</option>
                    <option value="alto">Alto</option>
                  </select>
                </label>
                <BuscadorSelect
                  label="Asignatura"
                  searchLabel="Buscar asignatura"
                  placeholder="Todas las asignaturas"
                  buscar={buscarAsignaturas}
                  allowInactive
                  value={borrador.asignaturaId}
                  onChange={(asignaturaId) => setBorrador((v) => ({ ...v, asignaturaId }))}
                />
              </>
            )}
            {reporte === "bloques-mas-impartidos" && (
              <label>
                Límite de bloques
                <input
                  type="number"
                  min="1"
                  max="100"
                  value={borrador.limite}
                  onChange={(e) => setBorrador((v) => ({ ...v, limite: e.target.value }))}
                />
              </label>
            )}
          </div>
          {errorFiltros && <p role="alert">{errorFiltros}</p>}
        </form>

        {reporte !== "asistencia-desempeno" && (
          <section className="reportes-graficos" aria-labelledby="reportes-graficos-titulo">
            <div className="reportes-resultados-heading">
              <div>
                <p className="reportes-eyebrow">VISUALIZACIÓN</p>
                <h2 id="reportes-graficos-titulo">Indicadores gráficos</h2>
                <p>
                  Los gráficos representan el conjunto completo de datos filtrados, no solo la
                  página actual.
                </p>
              </div>
            </div>
            {!aplicado ? (
              <p className="reportes-graficos-estado">
                Aplica los filtros para consultar los indicadores gráficos.
              </p>
            ) : (
              <>
                {resultadoGraficos.status === "loading" && (
                  <p className="reportes-graficos-estado">Calculando gráficos…</p>
                )}
                {resultadoGraficos.status === "error" && (
                  <div className="reportes-graficos-error" role="alert">
                    <p>No fue posible cargar los gráficos.</p>
                    <button
                      className="btn btn-secondary"
                      type="button"
                      onClick={resultadoGraficos.reload}
                    >
                      Reintentar gráficos
                    </button>
                  </div>
                )}
                {resultadoGraficos.status === "success" &&
                  (resultadoGraficos.data.graficos.length > 0 ? (
                    <div className="reportes-graficos-grid">
                      {resultadoGraficos.data.graficos.map((grafico) => (
                        <GraficoCard key={grafico.id} grafico={grafico} />
                      ))}
                    </div>
                  ) : (
                    <p className="reportes-graficos-estado">
                      No hay indicadores gráficos para este reporte.
                    </p>
                  ))}
              </>
            )}
          </section>
        )}

        <section className="reportes-exportacion" aria-label="Exportar reporte">
          <div>
            <h3>Exportar resultados</h3>
            <p>
              {reporte === "asistencia-desempeno"
                ? "El PDF incluye los cuatro informes y gráficos con los filtros aplicados."
                : "El PDF conserva los filtros y el orden aplicados. Los gráficos representan todos los datos filtrados."}
            </p>
          </div>
          <div className="reportes-exportacion-acciones">
            <button
              className="btn btn-secondary"
              type="button"
              disabled={exportando || !aplicado}
              onClick={() => void descargarReporte(false)}
            >
              <Download size={16} aria-hidden="true" />{" "}
              {exportando ? "Preparando PDF…" : "Exportar todos los resultados"}
            </button>
            <button
              className="btn btn-primary"
              type="button"
              disabled={
                exportando ||
                REPORTES_SIN_PAGINACION.has(reporte) ||
                resultado.status !== "success" ||
                resultado.data.items.length === 0
              }
              onClick={() => void descargarReporte(true)}
            >
              Exportar página actual
            </button>
          </div>
          {errorExportacion && (
            <p className="reportes-exportacion-error" role="alert">
              {errorExportacion}
            </p>
          )}
        </section>

        {!aplicado ? (
          <p className="reportes-graficos-estado">
            Aplica los filtros para consultar los resultados.
          </p>
        ) : reporte === "asistencia-desempeno" ? (
          <QueryContent
            query={resultadoAsistencia}
            onRetry={resultadoAsistencia.reload}
            loadingLabel="Cargando reportes de asistencia…"
            emptyMessage="Aplica filtros para consultar los datos de asistencia."
          >
            {(datos) => datos && <ReportesAsistenciaView datos={datos} />}
          </QueryContent>
        ) : (
          <>
            <div className="reportes-resultados-heading">
              <div>
                <h2>Resultados</h2>
                <p>Datos obtenidos del conjunto filtrado.</p>
              </div>
              {aplicado && resultado.status === "success" && (
                <span className="reportes-count">
                  {resultado.data.totalItems.toLocaleString("es-ES")} registros
                </span>
              )}
            </div>
            <QueryContent
              query={resultado}
              onRetry={resultado.reload}
              loadingLabel="Cargando reporte…"
              emptyMessage="No hay resultados para los filtros seleccionados."
            >
              {(pagina) => (
                <div className="card reportes-tabla-card">
                  <div className="reportes-tabla-scroll">
                    <table className="table reportes-tabla">
                      <thead>
                        <tr>
                          {columnas.map((columna) => {
                            const activa = orden.ordenarPor === columna;
                            return (
                              <th
                                key={columna}
                                scope="col"
                                aria-sort={
                                  activa
                                    ? orden.direccion === "asc"
                                      ? "ascending"
                                      : "descending"
                                    : "none"
                                }
                              >
                                <button
                                  type="button"
                                  className="reportes-orden"
                                  onClick={() => cambiarOrden(columna)}
                                  aria-label={`Ordenar por ${etiquetaColumna(columna)}${activa ? (orden.direccion === "asc" ? ", actualmente ascendente" : ", actualmente descendente") : ""}`}
                                >
                                  {etiquetaColumna(columna)}
                                  <span aria-hidden="true" className="reportes-orden-indicador">
                                    {activa ? (orden.direccion === "asc" ? "↑" : "↓") : "↕"}
                                  </span>
                                </button>
                              </th>
                            );
                          })}
                        </tr>
                      </thead>
                      <tbody>
                        {pagina.items.map((fila, indice) => (
                          <tr key={String(fila.id ?? fila.clave ?? indice)}>
                            {columnas.map((columna) => (
                              <td key={columna}>{formatearValor(valorColumna(fila, columna))}</td>
                            ))}
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                  {reporte === "comparacion-programas" && (
                    <TablasDistribucionComparacion filas={pagina.items} />
                  )}
                  {orden.ordenarPor && (
                    <p className="reportes-orden-resumen" role="status">
                      Ordenado por {etiquetaColumna(orden.ordenarPor)} ·{" "}
                      {orden.direccion === "asc" ? "Ascendente" : "Descendente"}
                    </p>
                  )}
                  <Pagination
                    label="Paginación de reportes"
                    page={pagina.page}
                    pageSize={pagina.pageSize}
                    totalItems={pagina.totalItems}
                    onPageChange={setPage}
                  />
                </div>
              )}
            </QueryContent>
          </>
        )}
      </div>
    </section>
  );
}

function valorColumna(fila: FilaReporte, clave: string): unknown {
  return clave
    .split(".")
    .reduce<unknown>(
      (valor, parte) =>
        typeof valor === "object" && valor !== null
          ? (valor as Record<string, unknown>)[parte]
          : undefined,
      fila,
    );
}

function TablasDistribucionComparacion({ filas }: { filas: FilaReporte[] }) {
  return (
    <div className="reportes-comparacion-distribuciones">
      {filas.map((fila, indice) => {
        const programa = String(fila.programaNombre ?? `Programa ${indice + 1}`);
        const asignaturas = Array.isArray(fila.porAsignatura)
          ? (fila.porAsignatura as FilaTablaAsistencia[])
          : [];
        const complejidades = Array.isArray(fila.porComplejidad)
          ? (fila.porComplejidad as FilaTablaAsistencia[])
          : [];
        return (
          <section
            key={String(fila.programaId ?? indice)}
            aria-label={`Distribuciones de ${programa}`}
          >
            <h3>Distribución · {programa}</h3>
            <TablaAsistencia
              titulo={`Por asignatura · ${programa}`}
              filas={asignaturas}
              columnas={[
                ["asignaturaNombre", "Asignatura"],
                ["imparticiones", "Imparticiones"],
                ["bloquesDistintos", "Bloques distintos"],
              ]}
            />
            <TablaAsistencia
              titulo={`Por complejidad · ${programa}`}
              filas={complejidades}
              columnas={[
                ["nivelComplejidad", "Complejidad"],
                ["imparticiones", "Imparticiones"],
              ]}
            />
          </section>
        );
      })}
    </div>
  );
}

function etiquetaColumna(clave: string): string {
  return clave.replace(/([a-z0-9])([A-Z])/g, "$1 $2").replace(/^./, (letra) => letra.toUpperCase());
}

function formatearValor(valor: unknown): string {
  if (valor === null || valor === undefined || valor === "") return "Sin datos";
  if (typeof valor === "boolean") return valor ? "Sí" : "No";
  if (typeof valor === "object") {
    const objeto = (item: Record<string, unknown>) =>
      Object.entries(item)
        .filter(([clave]) => !clave.endsWith("Id"))
        .map(([clave, contenido]) => `${etiquetaColumna(clave)}: ${formatearValor(contenido)}`)
        .join(" · ");
    return Array.isArray(valor)
      ? valor
          .map((item) =>
            typeof item === "object" && item !== null
              ? objeto(item as Record<string, unknown>)
              : formatearValor(item),
          )
          .join("; ")
      : objeto(valor as Record<string, unknown>);
  }
  return String(valor);
}

function SelectorHorarioReporte({
  programaId,
  value,
  onChange,
}: {
  programaId: string;
  value: string;
  onChange: (id: string) => void;
}) {
  const [page, setPage] = useState(1);
  const [seleccionado, setSeleccionado] = useState<{ id: string; etiqueta: string } | null>(null);
  const cargar = useCallback(
    (signal: AbortSignal) =>
      programaId
        ? listarHorarios({ programaId }, { page, pageSize: 20 }, signal)
        : Promise.resolve({ items: [], page: 1, pageSize: 20, totalItems: 0 }),
    [programaId, page],
  );
  const horarios = useApiQuery(cargar);
  const opciones =
    horarios.status === "success"
      ? horarios.data.items.map((horario) => ({
          id: horario.id,
          etiqueta: `${horario.periodoAcademico} · ${horario.estado} · ${horario.id.slice(0, 8)}`,
        }))
      : [];
  if (seleccionado && seleccionado.id === value && !opciones.some((opcion) => opcion.id === value))
    opciones.unshift(seleccionado);
  return (
    <div className="field">
      <label>
        Horario (opcional)
        <select
          value={value}
          disabled={!programaId || horarios.status === "loading"}
          onChange={(event) => {
            const id = event.target.value;
            setSeleccionado(opciones.find((opcion) => opcion.id === id) ?? null);
            onChange(id);
          }}
        >
          <option value="">
            {programaId ? "Todos los horarios" : "Selecciona primero un programa"}
          </option>
          {opciones.map((opcion) => (
            <option key={opcion.id} value={opcion.id}>
              {opcion.etiqueta}
            </option>
          ))}
        </select>
      </label>
      {programaId && horarios.status === "loading" && <small>Cargando horarios…</small>}
      {horarios.status === "error" && (
        <ErrorMessage error={horarios.error} onRetry={horarios.reload} />
      )}
      {horarios.status === "success" && horarios.data.totalItems > horarios.data.pageSize && (
        <Pagination
          label="Paginación de horarios para el reporte"
          page={horarios.data.page}
          pageSize={horarios.data.pageSize}
          totalItems={horarios.data.totalItems}
          onPageChange={setPage}
        />
      )}
    </div>
  );
}

function GraficoCard({ grafico, aviso }: { grafico: GraficoReporte; aviso?: string }) {
  const puntos = grafico.series.flatMap((serie) => serie.puntos);
  const valores = puntos
    .map((punto) => punto.valor)
    .filter((valor): valor is number => valor !== null);
  const maximo = Math.max(1, ...valores);
  const minimo = Math.min(0, ...valores);
  const rango = Math.max(1, maximo - minimo);

  return (
    <article className="card reportes-grafico-card">
      <header>
        <div>
          <h3>{grafico.titulo}</h3>
          <p>
            {grafico.ejeY} · {grafico.series.length}{" "}
            {grafico.series.length === 1 ? "serie" : "series"}
          </p>
        </div>
        <span className="reportes-grafico-tipo">{etiquetaTipoGrafico(grafico.tipo)}</span>
      </header>
      {aviso && <p className="reportes-grafico-aviso">{aviso}</p>}
      {valores.length === 0 ? (
        <p className="reportes-graficos-estado">Sin datos para representar.</p>
      ) : grafico.tipo === "lineas" ? (
        <GraficoLineas grafico={grafico} minimo={minimo} rango={rango} />
      ) : (
        <div
          className={
            grafico.tipo === "barrasHorizontales"
              ? "reportes-barras reportes-barras--horizontales"
              : "reportes-barras"
          }
        >
          {grafico.series.map((serie) => (
            <div className="reportes-serie" key={serie.nombre}>
              {grafico.series.length > 1 && <h4>{serie.nombre}</h4>}
              {serie.puntos.map((punto) => (
                <div className="reportes-barra-fila" key={punto.clave}>
                  <span className="reportes-barra-etiqueta" title={punto.etiqueta}>
                    {punto.etiqueta}
                  </span>
                  <div
                    className="reportes-barra-track"
                    role="img"
                    aria-label={`${punto.etiqueta}: ${punto.valor === null ? "sin datos" : punto.valor}`}
                  >
                    <span
                      className="reportes-barra-valor"
                      style={{
                        width: `${punto.valor === null ? 0 : Math.max(0, (punto.valor / maximo) * 100)}%`,
                      }}
                    />
                  </div>
                  <strong>
                    {punto.valor === null ? "Sin datos" : formatearNumero(punto.valor)}
                  </strong>
                </div>
              ))}
            </div>
          ))}
        </div>
      )}
      {grafico.tipo === "lineas" && (
        <div className="reportes-grafico-leyenda">
          {grafico.series.map((serie, indice) => (
            <span key={serie.nombre} className={`reportes-leyenda--${indice % 4}`}>
              {serie.nombre}
            </span>
          ))}
        </div>
      )}
    </article>
  );
}

type FilaTablaAsistencia = Record<string, unknown>;

function graficosAsistencia(datos: ReporteAsistencia): GraficoReporte[] {
  const puntos = (
    prefijo: string,
    filas: { id: string; etiqueta: string; valor: number | null }[],
  ) =>
    filas.map((fila) => ({
      clave: `${prefijo}-${fila.id}`,
      etiqueta: fila.etiqueta,
      valor: fila.valor,
    }));
  const complejidad = datos.desempenoHorarios.flatMap((horario) =>
    horario.porComplejidad.map((nivel) => ({
      id: `${horario.horarioId}-${nivel.nivel}`,
      etiqueta: `${horario.programaNombre} · ${horario.horarioId.slice(0, 8)} · ${nivel.nivel}`,
      valor: nivel.tasaAsistencia,
    })),
  );
  return [
    {
      id: "asistenciaComplejidad",
      titulo: "Tasa de asistencia por horario y complejidad",
      tipo: "barrasHorizontales",
      ejeX: "Horario y complejidad",
      ejeY: "Porcentaje",
      series: [
        { nombre: "Asistencia (%)", puntos: puntos("asistencia", complejidad.slice(0, 20)) },
      ],
    },
    {
      id: "correlacionComplejidad",
      titulo: "Correlación de complejidad y asistencia",
      tipo: "lineas",
      ejeX: "Programa y período",
      ejeY: "Pearson",
      series: [
        {
          nombre: "Correlación",
          puntos: puntos(
            "correlacion",
            datos.correlaciones.map((x) => ({
              id: `${x.programaId}-${x.periodoAcademico}`,
              etiqueta: `${x.programaNombre} · ${x.periodoAcademico}`,
              valor: x.correlacionPearson,
            })),
          ),
        },
      ],
    },
    {
      id: "inasistenciaBloques",
      titulo: "Tasa de inasistencia por bloque",
      tipo: "barrasHorizontales",
      ejeX: "Bloque",
      ejeY: "Porcentaje",
      series: [
        {
          nombre: "Inasistencia (%)",
          puntos: puntos(
            "inasistencia",
            datos.diezBloquesMayorInasistencia.map((x) => ({
              id: `${x.programaId}-${x.periodoAcademico}-${x.bloqueId}`,
              etiqueta: x.descripcion,
              valor: x.tasaInasistencia,
            })),
          ),
        },
      ],
    },
    {
      id: "solicitantesGrupo",
      titulo: "Asistencia de solicitantes frente a su grupo",
      tipo: "barras",
      ejeX: "Grupo",
      ejeY: "Porcentaje",
      series: [
        {
          nombre: "Solicitantes (%)",
          puntos: puntos(
            "solicitantes",
            datos.comparacionSolicitantes.map((x) => ({
              id: `${x.programaId}-${x.periodoAcademico}-${x.grupo}`,
              etiqueta: `${x.programaNombre} · ${x.grupo}`,
              valor: x.tasaSolicitantes,
            })),
          ),
        },
        {
          nombre: "Grupo (%)",
          puntos: puntos(
            "grupo",
            datos.comparacionSolicitantes.map((x) => ({
              id: `${x.programaId}-${x.periodoAcademico}-${x.grupo}`,
              etiqueta: `${x.programaNombre} · ${x.grupo}`,
              valor: x.tasaGrupo,
            })),
          ),
        },
      ],
    },
  ];
}

function ReportesAsistenciaView({ datos }: { datos: ReporteAsistencia }) {
  const desempeno = datos.desempenoHorarios.flatMap((horario) =>
    horario.porComplejidad.map((nivel) => ({
      horario: horario.horarioId,
      programa: horario.programaNombre,
      periodo: horario.periodoAcademico,
      ...nivel,
      claveFila: `${horario.horarioId}-${nivel.nivel}`,
    })),
  );
  return (
    <section aria-label="Resultados de asistencia y desempeño">
      <section className="reportes-graficos" aria-label="Gráficos de asistencia y desempeño">
        <div className="reportes-graficos-grid">
          {graficosAsistencia(datos).map((grafico) => (
            <GraficoCard
              key={grafico.id}
              grafico={grafico}
              aviso={
                grafico.id === "asistenciaComplejidad" && desempeno.length > 20
                  ? `Se muestran los primeros 20 de ${desempeno.length} puntos; la tabla incluye todos los resultados.`
                  : undefined
              }
            />
          ))}
        </div>
      </section>
      <TablaAsistencia
        titulo="Desempeño por horario y complejidad"
        filas={desempeno}
        columnas={[
          ["programa", "Programa"],
          ["periodo", "Período"],
          ["horario", "Horario"],
          ["nivel", "Complejidad"],
          ["imparticiones", "Imparticiones"],
          ["estudiantesEvaluados", "Estudiantes evaluados"],
          ["presentes", "Presentes"],
          ["ausentes", "Ausentes"],
          ["tardanzas", "Tardanzas"],
          ["justificadas", "Justificadas"],
          ["sinRegistro", "Sin registro"],
          ["tasaAsistencia", "Tasa de asistencia"],
          ["tasaInasistencia", "Tasa de inasistencia"],
        ]}
        porcentaje={["tasaAsistencia", "tasaInasistencia"]}
      />
      <TablaAsistencia
        titulo="Correlación entre complejidad y asistencia"
        filas={datos.correlaciones}
        columnas={[
          ["programaNombre", "Programa"],
          ["periodoAcademico", "Período"],
          ["imparticionesEvaluadas", "Imparticiones evaluadas"],
          ["estudiantesEvaluados", "Estudiantes evaluados"],
          ["correlacionPearson", "Correlación de Pearson"],
        ]}
        decimal={["correlacionPearson"]}
      />
      <TablaAsistencia
        titulo="Diez bloques con mayor inasistencia"
        filas={datos.diezBloquesMayorInasistencia}
        columnas={[
          ["descripcion", "Bloque"],
          ["programaNombre", "Programa"],
          ["periodoAcademico", "Período"],
          ["nivelComplejidad", "Complejidad"],
          ["creadorNombre", "Coordinador creador"],
          ["imparticiones", "Imparticiones"],
          ["estudiantesEvaluados", "Registros evaluados"],
          ["ausentes", "Ausentes"],
          ["justificadas", "Justificadas"],
          ["sinRegistro", "Sin registro"],
          ["tasaInasistencia", "Tasa de inasistencia"],
        ]}
        porcentaje={["tasaInasistencia"]}
      />
      <TablaAsistencia
        titulo="Solicitantes frente a su grupo"
        filas={datos.comparacionSolicitantes}
        columnas={[
          ["programaNombre", "Programa"],
          ["periodoAcademico", "Período"],
          ["grupo", "Grupo"],
          ["solicitantes", "Solicitantes"],
          ["registrosSolicitantes", "Registros de solicitantes"],
          ["tasaSolicitantes", "Tasa solicitantes"],
          ["registrosGrupo", "Registros del grupo"],
          ["tasaGrupo", "Tasa del grupo"],
          ["diferenciaPuntosPorcentuales", "Diferencia (p.p.)"],
        ]}
        porcentaje={["tasaSolicitantes", "tasaGrupo"]}
        decimal={["diferenciaPuntosPorcentuales"]}
      />
    </section>
  );
}

function TablaAsistencia({
  titulo,
  filas,
  columnas,
  porcentaje = [],
  decimal = [],
}: {
  titulo: string;
  filas: FilaTablaAsistencia[];
  columnas: [string, string][];
  porcentaje?: string[];
  decimal?: string[];
}) {
  const [orden, setOrden] = useState<{ clave: string; direccion: "asc" | "desc" } | null>(null);
  const filasOrdenadas = useMemo(() => {
    if (!orden) return filas;
    const factor = orden.direccion === "asc" ? 1 : -1;
    return [...filas].sort((a, b) => {
      const x = a[orden.clave];
      const y = b[orden.clave];
      if (x === null || x === undefined) return y === null || y === undefined ? 0 : 1;
      if (y === null || y === undefined) return -1;
      const comparacion =
        typeof x === "number" && typeof y === "number"
          ? x - y
          : String(x).localeCompare(String(y), "es", { numeric: true, sensitivity: "base" });
      return comparacion * factor;
    });
  }, [filas, orden]);
  return (
    <section className="reportes-tabla-asistencia">
      <h2>{titulo}</h2>
      {filas.length === 0 ? (
        <p>No hay datos suficientes para este reporte.</p>
      ) : (
        <div className="card reportes-tabla-card">
          <div className="reportes-tabla-scroll">
            <table className="table reportes-tabla" aria-label={titulo}>
              <thead>
                <tr>
                  {columnas.map(([clave, etiqueta]) => {
                    const activa = orden?.clave === clave;
                    return (
                      <th
                        key={etiqueta}
                        scope="col"
                        aria-sort={
                          activa ? (orden.direccion === "asc" ? "ascending" : "descending") : "none"
                        }
                      >
                        <button
                          type="button"
                          className="reportes-orden"
                          onClick={() =>
                            setOrden((actual) => ({
                              clave,
                              direccion:
                                actual?.clave === clave && actual.direccion === "asc"
                                  ? "desc"
                                  : "asc",
                            }))
                          }
                        >
                          {etiqueta}
                          <span aria-hidden="true">
                            {activa ? (orden.direccion === "asc" ? " ↑" : " ↓") : " ↕"}
                          </span>
                        </button>
                      </th>
                    );
                  })}
                </tr>
              </thead>
              <tbody>
                {filasOrdenadas.map((fila, indice) => (
                  <tr
                    key={String(
                      fila.claveFila ??
                        [fila.bloqueId, fila.programaId, fila.periodoAcademico, fila.grupo, indice]
                          .filter(Boolean)
                          .join("-"),
                    )}
                  >
                    {columnas.map(([clave]) => {
                      const valor = fila[clave];
                      const mostrar =
                        valor === null || valor === undefined
                          ? "Sin datos"
                          : porcentaje.includes(clave)
                            ? `${Number(valor).toFixed(2)} %`
                            : decimal.includes(clave)
                              ? Number(valor).toFixed(3)
                              : formatearValor(valor);
                      return <td key={clave}>{mostrar}</td>;
                    })}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </section>
  );
}

function GraficoLineas({
  grafico,
  minimo,
  rango,
}: {
  grafico: GraficoReporte;
  minimo: number;
  rango: number;
}) {
  const etiquetas = grafico.series[0]?.puntos ?? [];
  const x = (indice: number) =>
    etiquetas.length <= 1 ? 60 : 60 + (indice / (etiquetas.length - 1)) * 416;
  const y = (valor: number) => 166 - ((valor - minimo) / rango) * 142;
  return (
    <div className="reportes-lineas-contenedor">
      <svg viewBox="0 0 500 190" role="img" aria-label={grafico.titulo}>
        <line x1="60" y1="166" x2="476" y2="166" className="reportes-eje" />
        <text x="54" y="28" textAnchor="end" className="reportes-eje-etiqueta">
          {formatearNumero(minimo + rango)}
        </text>
        <text x="54" y="166" textAnchor="end" className="reportes-eje-etiqueta">
          {formatearNumero(minimo)}
        </text>
        {grafico.series.map((serie, indice) => {
          const segmentos: string[][] = [];
          serie.puntos.forEach((punto, i) => {
            if (punto.valor === null) {
              if (segmentos.at(-1)?.length) segmentos.push([]);
            } else {
              if (!segmentos.length) segmentos.push([]);
              segmentos[segmentos.length - 1].push(`${x(i)},${y(punto.valor)}`);
            }
          });
          return (
            <g key={serie.nombre}>
              {segmentos.map((segmento, posicion) => (
                <polyline
                  key={posicion}
                  points={segmento.join(" ")}
                  className={`reportes-linea reportes-linea--${indice % 4}`}
                />
              ))}
              {serie.puntos.map((punto, i) =>
                punto.valor === null ? null : (
                  <circle
                    key={punto.clave}
                    cx={x(i)}
                    cy={y(punto.valor)}
                    r="3.5"
                    className={`reportes-punto reportes-punto--${indice % 4}`}
                  />
                ),
              )}
            </g>
          );
        })}
      </svg>
      <div className="reportes-lineas-etiquetas">
        {etiquetas.map((punto) => (
          <span key={punto.clave} title={punto.etiqueta}>
            {punto.etiqueta}
          </span>
        ))}
      </div>
    </div>
  );
}

function etiquetaTipoGrafico(tipo: GraficoReporte["tipo"]): string {
  if (tipo === "barrasHorizontales") return "Barras horizontales";
  if (tipo === "lineas") return "Líneas";
  return "Barras";
}

function formatearNumero(valor: number): string {
  return new Intl.NumberFormat("es-ES", { maximumFractionDigits: 2 }).format(valor);
}
