import { useCallback, useId, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { CalendarDays, Eye, ListFilter, Plus, Search } from "lucide-react";
import { CATALOGOS_VACIOS, cargarCatalogos, nombreDe } from "../../api/catalogos";
import {
  ESTADOS_HORARIO,
  etiquetaEstadoHorario,
  listarHorarios,
  type EstadoHorario,
  type FiltrosHorarios,
} from "../../api/horarios";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { FilterSelect } from "../components/FilterSelect";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { formatearFechaHora } from "../format";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./HorariosPage.css";

const PAGE_SIZE = 20;

// Listado de horarios. Se puede filtrar por programa y por periodo académico
export function HorariosPage() {
  const headingId = useId();
  const [filtros, setFiltros] = useState<FiltrosHorarios>({});
  const [programa, setPrograma] = useState("");
  const [estado, setEstado] = useState("");
  const [periodo, setPeriodo] = useState("");
  const [page, setPage] = useState(1);

  const catalogosQuery = useApiQuery(cargarCatalogos);
  const catalogos = catalogosQuery.status === "success" ? catalogosQuery.data : CATALOGOS_VACIOS;

  const load = useCallback(
    (signal: AbortSignal) => listarHorarios(filtros, { page, pageSize: PAGE_SIZE }, signal),
    [filtros, page],
  );

  const horarios = useApiQuery(load);

  function aplicarFiltros(event: FormEvent) {
    event.preventDefault();
    setFiltros({
      programaId: programa || undefined,
      estado: (estado as EstadoHorario) || undefined,
      periodoAcademico: periodo.trim() || undefined,
    });
    setPage(1);
  }

  return (
    <section className="module horarios-page" aria-labelledby={headingId}>
      <header className="page-header horarios-header">
        <div className="horarios-header-content">
          <span className="horarios-header-icon" aria-hidden="true">
            <CalendarDays size={24} />
          </span>
          <div>
            <span className="horarios-eyebrow">Planificación académica</span>
            <h1 id={headingId}>Horarios</h1>
            <p>Generación automática, consulta y regeneración de horarios docentes.</p>
          </div>
        </div>

        <div className="header-actions">
          <Link className="btn btn-primary" to="/horarios/generar">
            <Plus size={18} aria-hidden="true" />
            Generar horario
          </Link>
        </div>
      </header>

      {catalogosQuery.status === "error" && (
        <ErrorMessage error={catalogosQuery.error} onRetry={catalogosQuery.reload} />
      )}

      <form
        className="horarios-filter-panel"
        aria-label="Filtros de horarios"
        onSubmit={aplicarFiltros}
      >
        <div className="horarios-panel-heading">
          <span className="horarios-panel-icon" aria-hidden="true">
            <ListFilter size={19} />
          </span>
          <div>
            <h2>Filtros de búsqueda</h2>
            <p>Encuentra horarios por programa, estado o período académico.</p>
          </div>
        </div>
        <div className="filters horarios-filtros">
          <label className="field">
            Programa
            <FilterSelect
              label="Filtrar por programa"
              placeholder="Todos los programas"
              value={programa}
              options={catalogos.programas.map((p) => ({
                value: p.id,
                label: p.nombre,
              }))}
              onChange={setPrograma}
            />
          </label>
          <label className="field">
            Estado
            <FilterSelect
              label="Filtrar por estado"
              placeholder="Todos los estados"
              value={estado}
              options={ESTADOS_HORARIO.map((e) => ({
                value: e,
                label: etiquetaEstadoHorario(e).replaceAll("_", " "),
              }))}
              onChange={setEstado}
            />
          </label>
          <label className="field">
            Período académico
            <input
              type="text"
              aria-label="Filtrar por periodo académico"
              placeholder="DD-MM-AAAA - DD-MM-AAAA"
              value={periodo}
              onChange={(event) => setPeriodo(event.target.value)}
            />
          </label>

          <button type="submit" className="btn horarios-filter-button">
            <Search size={17} aria-hidden="true" />
            Filtrar
          </button>
        </div>
      </form>

      <QueryContent
        query={horarios}
        onRetry={horarios.reload}
        loadingLabel="Cargando horarios…"
        emptyMessage="No hay horarios que coincidan con los filtros."
      >
        {(pagina) => (
          <div className="horarios-results">
            <p className="table-scroll-hint">Desliza la tabla para ver todas las columnas.</p>
            <div className="card horarios-table-card">
              <div className="horarios-table-heading">
                <div>
                  <h2>Listado de horarios</h2>
                  <p>Consulta los horarios y accede a su detalle.</p>
                </div>
              </div>
              <div className="horarios-table-scroll">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Programa</th>
                      <th scope="col">Periodo</th>
                      <th scope="col">Coordinador</th>
                      <th scope="col">Creado</th>
                      <th scope="col">Estado</th>
                      <th scope="col">Bloques</th>
                      <th scope="col">
                        <span className="visually-hidden">Acciones</span>
                      </th>
                    </tr>
                  </thead>

                  <tbody>
                    {pagina.items.map((horario) => (
                      <tr key={horario.id}>
                        <td>{nombreDe(catalogos.programas, horario.programaId)}</td>
                        <td className="horarios-periodo">{horario.periodoAcademico}</td>
                        <td>{nombreDe(catalogos.coordinadores, horario.coordinadorId)}</td>
                        <td>{formatearFechaHora(horario.fechaCreacion)}</td>
                        <td>
                          <span className={`badge badge--horario-${horario.estado}`}>
                            {etiquetaEstadoHorario(horario.estado).replaceAll("_", " ")}
                          </span>
                        </td>
                        <td>{horario.cantTotalBloques}</td>
                        <td className="cell-actions">
                          <Link
                            className="btn-icon table-action"
                            to={`/horarios/${horario.id}`}
                            aria-label={`Ver horario ${horario.periodoAcademico} de ${nombreDe(catalogos.programas, horario.programaId)}`}
                            title="Ver horario"
                          >
                            <Eye size={18} aria-hidden="true" />
                          </Link>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <Pagination
                label="Paginación de horarios"
                page={pagina.page}
                pageSize={pagina.pageSize}
                totalItems={pagina.totalItems}
                onPageChange={setPage}
              />
            </div>
          </div>
        )}
      </QueryContent>
    </section>
  );
}
