import { useCallback, useState } from "react";
import { Pencil, Plus, Trash2 } from "lucide-react";
import {
  cambiarEstadoAsignatura,
  eliminarAsignatura,
  listarAsignaturas,
  type Asignatura,
} from "../../api/program";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { EstadoEntidad } from "../components/EstadoEntidad";
import { Modal } from "../components/Modal";
import { QueryContent } from "../components/QueryContent";
import { AsignaturaForm } from "./AsignaturaForm";
import { AsociarAsignatura } from "./AsociarAsignatura";

/** Cantidad de asignaturas por página. */
const PAGE_SIZE = 10;

/** Pestaña de asignaturas: creación, edición, tabla paginada y asociación a programas. */
export function AsignaturasPanel() {
  const [page, setPage] = useState(1);
  const [refreshKey, setRefreshKey] = useState(0);
  const [editor, setEditor] = useState<{ asignatura?: Asignatura } | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [pendiente, setPendiente] = useState<Asignatura | null>(null);
  const eliminar = useApiMutation(eliminarAsignatura);
  const eliminando = eliminar.state.status === "loading";
  const load = useCallback(
    (signal: AbortSignal) => listarAsignaturas({ page, pageSize: PAGE_SIZE }, signal),
    [page],
  );
  const asignaturas = useApiQuery(load);

  function cancelarEliminacion() {
    if (eliminando) return;
    setPendiente(null);
    eliminar.reset();
  }

  async function confirmarEliminacion() {
    if (!pendiente) return;
    const resultado = await eliminar.run(pendiente.id);
    if (resultado.ok) {
      setPendiente(null);
      setNotice("Asignatura eliminada correctamente.");
      setPage(1);
      asignaturas.reload();
      setRefreshKey((k) => k + 1);
    }
  }

  function handleSaved() {
    const editando = editor?.asignatura !== undefined;
    setEditor(null);
    setNotice(
      editando ? "Asignatura actualizada correctamente." : "Asignatura creada correctamente.",
    );
    asignaturas.reload();
    setRefreshKey((k) => k + 1);
  }

  return (
    <div className="module-panel">
      <div className="module-toolbar">
        <button
          type="button"
          className="btn btn-primary"
          aria-label="+ Nueva asignatura"
          onClick={() => {
            setNotice(null);
            setEditor({});
          }}
        >
          <Plus size={18} aria-hidden="true" /> Nueva asignatura
        </button>
      </div>

      {notice && (
        <p className="notice" role="status">
          {notice}
        </p>
      )}

      <QueryContent
        query={asignaturas}
        onRetry={asignaturas.reload}
        loadingLabel="Cargando asignaturas…"
        emptyMessage="Todavía no hay asignaturas registradas."
      >
        {(data) => {
          const totalPages = Math.max(1, Math.ceil(data.totalItems / data.pageSize));
          return (
            <div className="card admin-table-card">
              <div className="admin-table-heading">
                <div>
                  <h2>Listado de asignaturas</h2>
                  <p>Consulta y administra las asignaturas registradas.</p>
                </div>
                <span>{data.totalItems} asignaturas</span>
              </div>
              <div
                className="admin-table-scroll"
                tabIndex={0}
                role="region"
                aria-label="Listado de asignaturas"
              >
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Nombre</th>
                      <th scope="col">
                        <span className="visually-hidden">Acciones</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((asignatura) => (
                      <tr key={asignatura.id}>
                        <td>{asignatura.nombre}</td>
                        <td className="cell-actions">
                          <EstadoEntidad
                            id={asignatura.id}
                            nombre={asignatura.nombre}
                            activo={asignatura.activo !== false}
                            accionEnTabla
                            cambiar={cambiarEstadoAsignatura}
                            onSaved={() => {
                              asignaturas.reload();
                              setRefreshKey((k) => k + 1);
                            }}
                          />
                          <button
                            type="button"
                            className="btn-icon table-action"
                            aria-label={`Editar ${asignatura.nombre}`}
                            title={`Editar ${asignatura.nombre}`}
                            onClick={() => {
                              setNotice(null);
                              setEditor({ asignatura });
                            }}
                          >
                            <Pencil aria-hidden="true" />
                          </button>
                          <button
                            type="button"
                            className="btn-icon table-action"
                            aria-label={`Eliminar ${asignatura.nombre}`}
                            title={`Eliminar ${asignatura.nombre}`}
                            onClick={() => {
                              setNotice(null);
                              eliminar.reset();
                              setPendiente(asignatura);
                            }}
                          >
                            <Trash2 aria-hidden="true" />
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <nav className="card-footer" aria-label="Paginación de asignaturas">
                <button
                  type="button"
                  className="btn"
                  onClick={() => setPage(page - 1)}
                  disabled={page <= 1}
                >
                  Anterior
                </button>
                <span>
                  Página {data.page} de {totalPages}
                </span>
                <button
                  type="button"
                  className="btn"
                  onClick={() => setPage(page + 1)}
                  disabled={page >= totalPages}
                >
                  Siguiente
                </button>
              </nav>
            </div>
          );
        }}
      </QueryContent>

      <AsociarAsignatura refreshKey={refreshKey} />

      {editor && (
        <Modal
          title={editor.asignatura ? "Editar asignatura" : "Nueva asignatura"}
          onClose={() => setEditor(null)}
        >
          <AsignaturaForm
            key={editor.asignatura?.id ?? "nueva"}
            asignatura={editor.asignatura}
            onSaved={handleSaved}
            onCancel={() => setEditor(null)}
          />
        </Modal>
      )}
      {pendiente && (
        <Modal title="Confirmar eliminación" onClose={cancelarEliminacion}>
          <p>
            ¿Deseas eliminar la asignatura <strong>{pendiente.nombre}</strong>?
          </p>
          {eliminar.state.status === "error" && <ErrorMessage error={eliminar.state.error} />}
          <div className="form-actions">
            <button
              type="button"
              className="btn"
              onClick={cancelarEliminacion}
              disabled={eliminando}
            >
              Cancelar
            </button>
            <button
              type="button"
              className="btn btn-danger"
              onClick={confirmarEliminacion}
              disabled={eliminando}
            >
              {eliminando ? "Eliminando…" : "Confirmar eliminación"}
            </button>
          </div>
        </Modal>
      )}
    </div>
  );
}
