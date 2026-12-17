import { useCallback, useId, useState, type FormEvent } from "react";
import { Building2, ListFilter, Pencil, Plus, Search } from "lucide-react";
import { Link, useLocation } from "react-router-dom";
import { listarAulas, type FiltrosAulas } from "../../api/aulas";
import { ApiError } from "../../api/errors";
import { useApiQuery } from "../../api/useApiQuery";
import { usePermisosAulas } from "../permisosAulas";
import { Pagination } from "../components/Pagination";
import { ErrorMessage } from "../components/ErrorMessage";
import { QueryContent } from "../components/QueryContent";
import { SuccessMessage } from "../components/SuccessMessage";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./AdministracionRedesign.css";

const PAGE_SIZE = 20;

export function AulasPage() {
  const headingId = useId();
  const location = useLocation();
  const aviso = (location.state as { aviso?: string } | null)?.aviso;
  const permisos = usePermisosAulas();

  const [filtros, setFiltros] = useState<FiltrosAulas>({});
  const [edificio, setEdificio] = useState("");
  const [page, setPage] = useState(1);

  const load = useCallback(
    (signal: AbortSignal) => listarAulas(filtros, { page, pageSize: PAGE_SIZE }, signal),
    [filtros, page],
  );
  const aulas = useApiQuery(load);

  function filtrar(event: FormEvent) {
    event.preventDefault();
    setFiltros({ edificio: edificio.trim() || undefined });
    setPage(1);
  }

  if (permisos.cargando) {
    return (
      <section className="module" aria-labelledby={headingId}>
        <h1 id={headingId}>Aulas</h1>
        <p>Cargando aulas…</p>
      </section>
    );
  }

  if (permisos.sinSesion || !permisos.puedeConsultar) {
    return (
      <section className="module" aria-labelledby={headingId}>
        <header className="page-header">
          <div>
            <h1 id={headingId}>Aulas</h1>
          </div>
        </header>
        <ErrorMessage error={new ApiError(permisos.sinSesion ? 401 : 403)} />
      </section>
    );
  }

  return (
    <section className="module admin-page" aria-labelledby={headingId}>
      <header className="page-header admin-header">
        <div className="admin-header-content">
          <span className="admin-header-icon">
            <Building2 aria-hidden="true" />
          </span>
          <div>
            <span className="admin-eyebrow">Administración académica</span>
            <h1 id={headingId}>Aulas</h1>
            <p>Registro y consulta de las aulas disponibles, con su edificio y capacidad.</p>
          </div>
        </div>
        {permisos.puedeGestionar && (
          <Link className="btn btn-primary" to="/aulas/nueva" aria-label="+ Nueva aula">
            <Plus size={18} aria-hidden="true" /> Nueva aula
          </Link>
        )}
      </header>

      {aviso && <SuccessMessage message={aviso} />}

      <form className="admin-filter-panel" aria-label="Filtros de aulas" onSubmit={filtrar}>
        <div className="admin-panel-heading">
          <ListFilter aria-hidden="true" />
          <div>
            <h2>Filtros de búsqueda</h2>
            <p>Encuentra aulas por edificio.</p>
          </div>
        </div>
        <div className="filters">
          <input
            type="text"
            aria-label="Filtrar por edificio"
            placeholder="Edificio"
            value={edificio}
            onChange={(event) => setEdificio(event.target.value)}
          />
          <button type="submit" className="btn">
            <Search size={17} aria-hidden="true" /> Filtrar
          </button>
        </div>
      </form>

      <QueryContent
        query={aulas}
        onRetry={aulas.reload}
        loadingLabel="Cargando aulas…"
        emptyMessage={
          filtros.edificio
            ? "No hay aulas que coincidan con el filtro."
            : "Todavía no hay aulas registradas."
        }
      >
        {(pagina) => (
          <div className="card admin-table-card">
            <div className="admin-table-heading">
              <div>
                <h2>Listado de aulas</h2>
                <p>Consulta los espacios registrados y su capacidad.</p>
              </div>
              <span>{pagina.totalItems} aulas</span>
            </div>
            <div
              className="admin-table-scroll"
              tabIndex={0}
              role="region"
              aria-label="Listado de aulas"
            >
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Edificio</th>
                    <th scope="col">Capacidad</th>
                    {permisos.puedeGestionar && (
                      <th scope="col">
                        <span className="visually-hidden">Acciones</span>
                      </th>
                    )}
                  </tr>
                </thead>
                <tbody>
                  {pagina.items.map((aula) => (
                    <tr key={aula.id}>
                      <td>{aula.edificio}</td>
                      <td>{aula.capacidad}</td>
                      {permisos.puedeGestionar && (
                        <td className="cell-actions">
                          <Link
                            className="btn-icon table-action"
                            to={`/aulas/${aula.id}/editar`}
                            aria-label={`Editar aula de ${aula.edificio} con capacidad ${aula.capacidad}`}
                            title={`Editar aula de ${aula.edificio} con capacidad ${aula.capacidad}`}
                          >
                            <Pencil aria-hidden="true" />
                          </Link>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            <Pagination
              label="Paginación de aulas"
              page={pagina.page}
              pageSize={pagina.pageSize}
              totalItems={pagina.totalItems}
              onPageChange={setPage}
            />
          </div>
        )}
      </QueryContent>
    </section>
  );
}
