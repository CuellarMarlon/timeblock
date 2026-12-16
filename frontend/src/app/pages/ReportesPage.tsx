import { useCallback, useMemo, useState, type FormEvent } from "react";
import {
  listarReporte,
  obtenerGraficosReporte,
  TIPOS_REPORTE,
  type FiltrosReporte,
  type TipoReporte,
  type OrdenReporte,
  type GraficoReporte,
} from "../../api/reportes";
import type { FilaReporte } from "../../api/reportes";
import { useApiQuery } from "../../api/useApiQuery";
import { exportarReportePdf } from "../../api/exportaciones";
import { ExportacionesPanel } from "./ExportacionesPanel";
import { puedeConsultarReportes } from "../permisosExportaciones";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { useSesionActual } from "../useSesionActual";
import "./ReportesPage.css";

const PAGE_SIZE = 20;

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
    "porAsignatura",
    "porComplejidad",
  ],
};
const COLUMNAS_SIN_ORDEN = new Set(["porAsignatura", "porComplejidad"]);
const REPORTES_SIN_PAGINACION = new Set<TipoReporte>([
  "bloques-mas-impartidos",
  "comparacion-programas",
]);

export function ReportesPage() {
  const sesion = useSesionActual();
  const [reporte, setReporte] = useState<TipoReporte>(TIPOS_REPORTE[0]);
  const [filtros, setFiltros] = useState<FiltrosReporte>(FILTROS_INICIALES);
  const [aplicado, setAplicado] = useState(false);
  const [borrador, setBorrador] = useState({
    programaId: "",
    programaIds: "",
    coordinadorId: "",
    asignaturaId: "",
    periodoAcademico: "",
    desde: "",
    hasta: "",
    estado: "",
    complejidad: "",
    tipoActividad: "",
    limite: "10",
  });
  const [page, setPage] = useState(1);
  const [orden, setOrden] = useState<OrdenReporte>({});
  const [exportando, setExportando] = useState(false);
  const [errorExportacion, setErrorExportacion] = useState("");
  const [errorFiltros, setErrorFiltros] = useState("");

  const load = useCallback(
    (signal: AbortSignal) =>
      aplicado
        ? listarReporte(reporte, { ...filtros, ...orden, page, pageSize: PAGE_SIZE }, signal)
        : Promise.resolve({ items: [], page: 1, pageSize: PAGE_SIZE, totalItems: 0 }),
    [reporte, filtros, orden, page, aplicado],
  );
  const resultado = useApiQuery(load);
  const loadGraficos = useCallback(
    (signal: AbortSignal) =>
      aplicado
        ? obtenerGraficosReporte(reporte, filtros, signal)
        : Promise.resolve({ graficos: [] }),
    [reporte, filtros, aplicado],
  );
  const resultadoGraficos = useApiQuery(loadGraficos);
  const descripcion = useMemo(
    () => REPORTES.find((item) => item.id === reporte)?.descripcion ?? "",
    [reporte],
  );

  function aplicarFiltros(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const idsEntrada =
      reporte === "comparacion-programas"
        ? borrador.programaIds
            .split(",")
            .map((id) => id.trim())
            .filter(Boolean)
        : [];
    const ids = [...new Set(idsEntrada)];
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
    setFiltros(FILTROS_INICIALES);
    setOrden({});
    setBorrador({
      programaId: "",
      programaIds: "",
      coordinadorId: "",
      asignaturaId: "",
      periodoAcademico: "",
      desde: "",
      hasta: "",
      estado: "",
      complejidad: "",
      tipoActividad: "",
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
      <header className="page-header">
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
            aria-selected={reporte === item.id}
            className={reporte === item.id ? "reportes-tab reportes-tab--active" : "reportes-tab"}
            onClick={() => cambiarReporte(item.id)}
          >
            <span className="reportes-tab-index">0{index + 1}</span>
            <span>{item.titulo}</span>
          </button>
        ))}
      </div>

      <div className="reportes-intro">
        <div>
          <h2>{REPORTES.find((item) => item.id === reporte)?.titulo}</h2>
          <p>{descripcion}</p>
        </div>
        <span className="reportes-tag">Reporte oficial</span>
      </div>

      <form className="reportes-filtros" aria-label="Filtros del reporte" onSubmit={aplicarFiltros}>
        <div className="reportes-filtros-heading">
          <div>
            <h3>Filtros de consulta</h3>
            <p>Acota los resultados sin perder la visión general.</p>
          </div>
          <button className="btn btn-primary" type="submit">
            Aplicar filtros
          </button>
        </div>
        <div className="reportes-filtros-grid">
          {reporte !== "comparacion-programas" && (
            <label>
              Programa / ID de programa
              <input
                value={borrador.programaId}
                onChange={(e) => setBorrador((v) => ({ ...v, programaId: e.target.value }))}
                required={reporte !== "horarios-validados"}
                placeholder={
                  reporte === "horarios-validados" ? "Todos los programas" : "ID de programa"
                }
              />
            </label>
          )}
          {reporte === "comparacion-programas" && (
            <label>
              IDs de programas separados por comas
              <input
                required
                value={borrador.programaIds}
                onChange={(e) => setBorrador((v) => ({ ...v, programaIds: e.target.value }))}
                placeholder="ID-1, ID-2"
              />
            </label>
          )}
          {reporte === "horarios-validados" && (
            <label>
              ID de coordinador
              <input
                required
                value={borrador.coordinadorId}
                onChange={(e) => setBorrador((v) => ({ ...v, coordinadorId: e.target.value }))}
              />
            </label>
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
              <label>
                ID de asignatura
                <input
                  value={borrador.asignaturaId}
                  onChange={(e) => setBorrador((v) => ({ ...v, asignaturaId: e.target.value }))}
                  placeholder="Todas las asignaturas"
                />
              </label>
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

      <section className="reportes-graficos" aria-labelledby="reportes-graficos-titulo">
        <div className="reportes-resultados-heading">
          <div>
            <p className="reportes-eyebrow">VISUALIZACIÓN</p>
            <h2 id="reportes-graficos-titulo">Indicadores gráficos</h2>
            <p>
              Los gráficos representan el conjunto completo de datos filtrados, no solo la página
              actual.
            </p>
          </div>
        </div>
        {resultadoGraficos.status === "loading" && (
          <p className="reportes-graficos-estado">Calculando gráficos…</p>
        )}
        {resultadoGraficos.status === "error" && (
          <div className="reportes-graficos-error" role="alert">
            <p>No fue posible cargar los gráficos.</p>
            <button className="btn btn-secondary" type="button" onClick={resultadoGraficos.reload}>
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
      </section>

      <section className="reportes-exportacion" aria-label="Exportar reporte">
        <div>
          <h3>Exportar resultados</h3>
          <p>
            El PDF conserva los filtros y el orden aplicados. Los gráficos representan todos los
            datos filtrados.
          </p>
        </div>
        <div className="reportes-exportacion-acciones">
          <button
            className="btn btn-secondary"
            type="button"
            disabled={exportando || !aplicado}
            onClick={() => void descargarReporte(false)}
          >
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

      <div className="reportes-resultados-heading">
        <div>
          <h2>Resultados</h2>
          <p>Datos obtenidos del conjunto filtrado.</p>
        </div>
        {resultado.status === "success" && (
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
                          {COLUMNAS_SIN_ORDEN.has(columna) ? (
                            etiquetaColumna(columna)
                          ) : (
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
                          )}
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
      {sesion.status === "success" && <ExportacionesPanel rol={sesion.data.rol} />}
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

function GraficoCard({ grafico }: { grafico: GraficoReporte }) {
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
          {grafico.series.map((serie) => (
            <span key={serie.nombre}>{serie.nombre}</span>
          ))}
        </div>
      )}
    </article>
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
    etiquetas.length <= 1 ? 50 : 24 + (indice / (etiquetas.length - 1)) * 452;
  const y = (valor: number) => 166 - ((valor - minimo) / rango) * 142;
  return (
    <div className="reportes-lineas-contenedor">
      <svg viewBox="0 0 500 190" role="img" aria-label={grafico.titulo}>
        <line x1="24" y1="166" x2="476" y2="166" className="reportes-eje" />
        {grafico.series.map((serie, indice) => {
          const coords = serie.puntos
            .map((punto, i) => (punto.valor === null ? null : `${x(i)},${y(punto.valor)}`))
            .filter(Boolean)
            .join(" ");
          return (
            <g key={serie.nombre}>
              <polyline
                points={coords}
                className={`reportes-linea reportes-linea--${indice % 4}`}
              />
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
