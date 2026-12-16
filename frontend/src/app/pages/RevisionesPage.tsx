import { useCallback, useId, useState } from "react";
import { Link } from "react-router-dom";
import { CATALOGOS_VACIOS, cargarCatalogos, nombreDe } from "../../api/catalogos";
import { listarRevisiones, type DecisionRevision } from "../../api/revisiones";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { formatearFechaHora } from "../format";
import { useSesionActual } from "../useSesionActual";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";

const PAGE_SIZE = 20;

const DECISION_LABEL: Record<DecisionRevision, string> = {
  aprobado: "Aprobado",
  solicitarNuevaGeneracion: "Nueva generación",
};

/**
 * Bandeja de revisiones. El coordinador ve el trabajo pendiente de regenerar y el
 * jefe consulta sus revisiones. La API limita cada listado al alcance del usuario.
 */
export function RevisionesPage() {
  const headingId = useId();
  const sesion = useSesionActual();
  const esCoordinador = sesion.status === "success" && sesion.data.rol === "coordinador";

  const [soloPendientes, setSoloPendientes] = useState(true);
  const [page, setPage] = useState(1);

  const catalogosQuery = useApiQuery(cargarCatalogos);
  const catalogos = catalogosQuery.status === "success" ? catalogosQuery.data : CATALOGOS_VACIOS;

  const load = useCallback(
    (signal: AbortSignal) =>
      listarRevisiones(
        { pendienteRegeneracion: soloPendientes || undefined },
        { page, pageSize: PAGE_SIZE },
        signal,
      ),
    [soloPendientes, page],
  );
  const revisiones = useApiQuery(load);

  return (
    <section className="module" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Revisiones</h1>
          <p>Revisiones de horarios y regeneraciones pendientes.</p>
        </div>
      </header>

      {catalogosQuery.status === "error" && (
        <ErrorMessage error={catalogosQuery.error} onRetry={catalogosQuery.reload} />
      )}

      <label>
        <input
          type="checkbox"
          checked={soloPendientes}
          onChange={(e) => {
            setSoloPendientes(e.target.checked);
            setPage(1);
          }}
        />{" "}
        Solo pendientes de regenerar
      </label>

      <QueryContent
        query={revisiones}
        onRetry={revisiones.reload}
        loadingLabel="Cargando revisiones…"
        emptyMessage={
          soloPendientes ? "No hay horarios pendientes de regenerar." : "No hay revisiones."
        }
      >
        {(pagina) => (
          <div className="card">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Programa</th>
                  <th scope="col">Fecha</th>
                  <th scope="col">Decisión</th>
                  <th scope="col">Estado del horario</th>
                  <th scope="col">
                    <span className="visually-hidden">Acciones</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {pagina.items.map((revision) => {
                  const pendiente =
                    revision.decision === "solicitarNuevaGeneracion" &&
                    !revision.horarioSustitutoId;
                  return (
                    <tr key={revision.id}>
                      <td>{nombreDe(catalogos.programas, revision.programaId)}</td>
                      <td>{formatearFechaHora(revision.fechaRevision)}</td>
                      <td>{DECISION_LABEL[revision.decision]}</td>
                      <td>
                        <span className="badge">{revision.estadoHorario}</span>
                      </td>
                      <td className="cell-actions">
                        <Link className="btn" to={`/horarios/${revision.horarioId}`}>
                          Ver horario
                        </Link>
                        {revision.horarioSustitutoId && (
                          <Link className="btn" to={`/horarios/${revision.horarioSustitutoId}`}>
                            Ver sustituto
                          </Link>
                        )}
                        {esCoordinador && pendiente && (
                          <Link
                            className="btn btn-primary"
                            to={`/revisiones/${revision.id}/regenerar`}
                          >
                            Generar sustituto
                          </Link>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>

            <Pagination
              label="Paginación de revisiones"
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
