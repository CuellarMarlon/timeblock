import { useCallback, useMemo, useState } from "react";
import { Pencil, Plus, Search, ShieldCheck, Trash2, UsersRound } from "lucide-react";
import {
  cambiarEstadoPersona,
  eliminarPersona,
  listarPersonas,
  type Persona,
} from "../../api/persons";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { EstadoEntidad } from "../components/EstadoEntidad";
import { Modal } from "../components/Modal";
import { QueryContent } from "../components/QueryContent";
import { PersonaForm } from "./PersonaForm";
import { detallePerfil, TIPO_LABEL } from "./personaLabels";
import { AutorizacionesModal } from "./AutorizacionesModal";
import "./AdministracionRedesign.css";

const MAX_PAGE_SIZE = 100;
const PAGE_SIZE = 10;

/** Módulo de personas: cabecera con alta, listado con perfiles y formulario en modal. */
export function PersonasPanel() {
  const [page, setPage] = useState(1);
  const [busqueda, setBusqueda] = useState("");
  const [editor, setEditor] = useState<{ persona?: Persona } | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [autorizando, setAutorizando] = useState<Persona | null>(null);
  const [pendiente, setPendiente] = useState<Persona | null>(null);
  const eliminar = useApiMutation(eliminarPersona);
  const eliminando = eliminar.state.status === "loading";
  const load = useCallback(
    async (signal: AbortSignal) => {
      const nombre = busqueda.trim() || undefined;
      const resultado = await listarPersonas({ page, pageSize: PAGE_SIZE, nombre }, signal);
      const ultima = Math.max(1, Math.ceil(resultado.totalItems / resultado.pageSize));
      return page > ultima
        ? listarPersonas({ page: ultima, pageSize: PAGE_SIZE, nombre }, signal)
        : resultado;
    },
    [page, busqueda],
  );
  const personas = useApiQuery(load);
  const loadCoordinadores = useCallback(async (signal: AbortSignal) => {
    const primera = await listarPersonas(
      { page: 1, pageSize: MAX_PAGE_SIZE, tipoPerfil: "coordinador" },
      signal,
    );
    const items = [...primera.items];
    const totalPages = Math.ceil(primera.totalItems / primera.pageSize);
    for (let pagina = 2; pagina <= totalPages; pagina++) {
      const siguiente = await listarPersonas(
        { page: pagina, pageSize: MAX_PAGE_SIZE, tipoPerfil: "coordinador" },
        signal,
      );
      items.push(...siguiente.items);
    }
    return items.filter((persona) => persona.perfil.tipo === "coordinador");
  }, []);
  const coordinadores = useApiQuery(loadCoordinadores);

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
      setNotice("Persona eliminada correctamente.");
      setPage(1);
      personas.reload();
      coordinadores.reload();
    }
  }

  const nombres = useMemo(() => {
    if (coordinadores.status !== "success") return new Map<string, string>();
    return new Map(
      coordinadores.data.map((p) => [
        p.id,
        `${p.nombre}${p.activo === false ? " (inactivo)" : ""}`,
      ]),
    );
  }, [coordinadores]);

  function handleSaved() {
    const editando = editor?.persona !== undefined;
    setEditor(null);
    setNotice(editando ? "Persona actualizada correctamente." : "Persona creada correctamente.");
    setPage(1);
    personas.reload();
    coordinadores.reload();
  }

  return (
    <section className="module admin-page" aria-labelledby="personas-titulo">
      <header className="page-header admin-header">
        <div className="admin-header-content">
          <span className="admin-header-icon">
            <UsersRound aria-hidden="true" />
          </span>
          <div>
            <span className="admin-eyebrow">Administración académica</span>
            <h1 id="personas-titulo">Personas y perfiles</h1>
            <p>Gestión de estudiantes, coordinadores académicos y jefes de departamento.</p>
          </div>
        </div>
        <button
          type="button"
          className="btn btn-primary"
          aria-label="+ Nueva persona"
          disabled={personas.status !== "success"}
          onClick={() => {
            setNotice(null);
            setEditor({});
          }}
        >
          <Plus size={18} aria-hidden="true" /> Nueva persona
        </button>
      </header>

      <div className="admin-filter-panel">
        <label className="admin-search">
          Buscar persona
          <span>
            <Search size={18} aria-hidden="true" />
            <input
              type="search"
              placeholder="Nombre de la persona"
              value={busqueda}
              onChange={(event) => {
                setBusqueda(event.target.value);
                setPage(1);
              }}
            />
          </span>
        </label>
      </div>

      {notice && (
        <p className="notice" role="status">
          {notice}
        </p>
      )}

      {coordinadores.status === "error" && (
        <div>
          <p>
            No se pudieron cargar los coordinadores. Los nombres y formularios pueden no estar
            disponibles.
          </p>
          <ErrorMessage error={coordinadores.error} onRetry={coordinadores.reload} />
        </div>
      )}

      <QueryContent
        query={personas}
        onRetry={personas.reload}
        loadingLabel="Cargando personas…"
        emptyMessage={
          busqueda.trim()
            ? "No hay personas que coincidan con la búsqueda."
            : "Todavía no hay personas registradas."
        }
      >
        {(data) => {
          const totalPages = Math.max(1, Math.ceil(data.totalItems / data.pageSize));
          return (
            <div className="card admin-table-card">
              <div className="admin-table-heading">
                <div>
                  <h2>Listado de personas</h2>
                  <p>Consulta y administra los perfiles registrados.</p>
                </div>
                <span>{data.totalItems} personas</span>
              </div>
              <div
                className="admin-table-scroll"
                tabIndex={0}
                role="region"
                aria-label="Listado de personas"
              >
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Nombre</th>
                      <th scope="col">Perfil</th>
                      <th scope="col">Detalle</th>
                      <th scope="col">Estado</th>
                      <th scope="col">
                        <span className="visually-hidden">Acciones</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((persona) => (
                      <tr key={persona.id}>
                        <td>{persona.nombre}</td>
                        <td>
                          <span className={`badge badge--${persona.perfil.tipo}`}>
                            {TIPO_LABEL[persona.perfil.tipo]}
                          </span>
                        </td>
                        <td>
                          {detallePerfil(
                            persona.perfil,
                            persona.perfil.tipo === "estudiante"
                              ? (nombres.get(persona.perfil.coordinadorId) ??
                                  (coordinadores.status === "loading"
                                    ? "Cargando coordinador…"
                                    : undefined))
                              : undefined,
                          )}
                        </td>
                        <td>
                          <span
                            className={`badge ${persona.activo !== false ? "badge--libre" : ""}`}
                          >
                            {persona.activo !== false ? "Activo" : "Inactivo"}
                          </span>
                        </td>
                        <td className="cell-actions">
                          <EstadoEntidad
                            id={persona.id}
                            nombre={persona.nombre}
                            activo={persona.activo !== false}
                            cambiar={cambiarEstadoPersona}
                            onSaved={() => {
                              personas.reload();
                              coordinadores.reload();
                            }}
                            mostrarEstado={false}
                            accionEnTabla
                          />
                          {persona.perfil.tipo === "coordinador" && (
                            <button
                              type="button"
                              className="btn-icon table-action"
                              aria-label="Autorizaciones"
                              title="Autorizaciones"
                              onClick={() => setAutorizando(persona)}
                            >
                              <ShieldCheck aria-hidden="true" />
                            </button>
                          )}
                          <button
                            type="button"
                            className="btn-icon table-action"
                            aria-label={`Editar ${persona.nombre}`}
                            title={`Editar ${persona.nombre}`}
                            onClick={() => {
                              setNotice(null);
                              setEditor({ persona });
                            }}
                          >
                            <Pencil aria-hidden="true" />
                          </button>
                          <button
                            type="button"
                            className="btn-icon table-action"
                            aria-label={`Eliminar ${persona.nombre}`}
                            title={`Eliminar ${persona.nombre}`}
                            onClick={() => {
                              setNotice(null);
                              eliminar.reset();
                              setPendiente(persona);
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

              <nav className="card-footer" aria-label="Paginación de personas">
                <button
                  type="button"
                  className="btn"
                  onClick={() => setPage(data.page - 1)}
                  disabled={data.page <= 1}
                >
                  Anterior
                </button>
                <span>
                  Página {data.page} de {totalPages}
                </span>
                <button
                  type="button"
                  className="btn"
                  onClick={() => setPage(data.page + 1)}
                  disabled={data.page >= totalPages}
                >
                  Siguiente
                </button>
              </nav>
            </div>
          );
        }}
      </QueryContent>

      {editor && (
        <Modal
          title={editor.persona ? "Editar persona" : "Nueva persona"}
          onClose={() => setEditor(null)}
        >
          <QueryContent
            query={coordinadores}
            onRetry={coordinadores.reload}
            loadingLabel="Cargando coordinadores…"
            isEmpty={() => false}
          >
            {(datos) => (
              <PersonaForm
                key={editor.persona?.id ?? "nueva"}
                persona={editor.persona}
                coordinadores={datos}
                onSaved={handleSaved}
                onCancel={() => setEditor(null)}
              />
            )}
          </QueryContent>
        </Modal>
      )}
      {autorizando && (
        <AutorizacionesModal coordinador={autorizando} onClose={() => setAutorizando(null)} />
      )}
      {pendiente && (
        <Modal title="Confirmar eliminación" onClose={cancelarEliminacion}>
          <p>
            ¿Deseas eliminar a <strong>{pendiente.nombre}</strong> y su perfil?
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
    </section>
  );
}
