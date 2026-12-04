import { useCallback, useState } from "react";
import { listarCuentas } from "../../api/cuentas";
import { useApiQuery } from "../../api/useApiQuery";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import "./ProgramasPage.css";

const PAGE_SIZE = 10;

interface CuentasListaProps {
  /** Cambia cuando se crea o modifica una cuenta, para recargar el listado. */
  refreshKey: number;
  seleccionada: string | null;
  onSeleccionar: (cuentaId: string) => void;
}

/** Listado paginado de cuentas, con acceso a su gestión. */
export function CuentasLista({ refreshKey, seleccionada, onSeleccionar }: CuentasListaProps) {
  const [page, setPage] = useState(1);

  const load = useCallback(
    (signal: AbortSignal) => {
      void refreshKey;
      return listarCuentas({}, { page, pageSize: PAGE_SIZE }, signal);
    },
    [page, refreshKey],
  );
  const cuentas = useApiQuery(load);

  return (
    <section className="module-panel" aria-labelledby="cuentas-lista-titulo">
      <h2 id="cuentas-lista-titulo">Cuentas</h2>

      <QueryContent
        query={cuentas}
        onRetry={cuentas.reload}
        loadingLabel="Cargando cuentas…"
        emptyMessage="Todavía no hay cuentas registradas."
      >
        {(pagina) => (
          <div className="card">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Usuario</th>
                  <th scope="col">Tipo</th>
                  <th scope="col">Estado</th>
                  <th scope="col">
                    <span className="visually-hidden">Acciones</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {pagina.items.map((cuenta) => (
                  <tr key={cuenta.id}>
                    <td>{cuenta.usuario}</td>
                    <td>{cuenta.esAdministradora ? "Administrativa" : "Académica"}</td>
                    <td>
                      <span
                        className={`badge ${cuenta.activa ? "badge--libre" : "badge--ocupada"}`}
                      >
                        {cuenta.activa ? "Activa" : "Desactivada"}
                      </span>
                    </td>
                    <td className="cell-actions">
                      <button
                        type="button"
                        className="btn"
                        aria-pressed={seleccionada === cuenta.id}
                        aria-label={`Gestionar la cuenta ${cuenta.usuario}`}
                        onClick={() => onSeleccionar(cuenta.id)}
                      >
                        Gestionar
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <Pagination
              label="Paginación de cuentas"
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
