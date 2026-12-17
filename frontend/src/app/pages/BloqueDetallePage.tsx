import { useCallback, useId, useState } from "react";
import { Link, useLocation, useNavigate, useParams } from "react-router-dom";
import {
  asociarBloqueAPrograma,
  desasociarBloqueDePrograma,
  cambiarEstadoBloque,
  eliminarBloque,
  etiquetaNivelComplejidad,
  etiquetaTipoActividad,
  obtenerBloque,
  type Bloque,
} from "../../api/bloques";
import { CATALOGOS_VACIOS, cargarCatalogos, nombreDe, type Catalogos } from "../../api/catalogos";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { EstadoEntidad } from "../components/EstadoEntidad";
import { Modal } from "../components/Modal";
import { QueryContent } from "../components/QueryContent";
import { SelectField } from "../components/SelectField";
import { SuccessMessage } from "../components/SuccessMessage";
import { useSesionActual } from "../useSesionActual";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

// Muestra un bloque y deja asociarlo a más programas
export function BloqueDetallePage() {
  const headingId = useId();
  const { bloqueId = "" } = useParams();
  const location = useLocation();
  const navigate = useNavigate();
  const sesion = useSesionActual();
  // Aviso que manda el formulario después de crear o editar el bloque
  const avisoInicial = (location.state as { aviso?: string } | null)?.aviso;

  const catalogosQuery = useApiQuery(cargarCatalogos);
  const catalogos = catalogosQuery.status === "success" ? catalogosQuery.data : CATALOGOS_VACIOS;

  const load = useCallback((signal: AbortSignal) => obtenerBloque(bloqueId, signal), [bloqueId]);
  const bloque = useApiQuery(load);
  const puedeModificar =
    bloque.status === "success" &&
    sesion.status === "success" &&
    sesion.data.rol === "coordinador" &&
    sesion.data.personaId === bloque.data.coordinadorId;

  // La mutación se queda aquí y no en el detalle: al recargar el bloque el detalle
  // se vuelve a montar y se perdería el aviso de éxito
  const asociar = useApiMutation(asociarBloqueAPrograma);
  const desvincular = useApiMutation(desasociarBloqueDePrograma);
  const eliminar = useApiMutation(eliminarBloque);
  const [confirmarBloque, setConfirmarBloque] = useState(false);
  const [asociado, setAsociado] = useState<string | null>(null);
  const [desvinculado, setDesvinculado] = useState<string | null>(null);
  const [pendiente, setPendiente] = useState<{ id: string; nombre: string } | null>(null);
  const desvinculando = desvincular.state.status === "loading";
  const eliminando = eliminar.state.status === "loading";

  function cerrarEliminar() {
    if (eliminando) return;
    setConfirmarBloque(false);
    eliminar.reset();
  }

  async function confirmarEliminar() {
    const resultado = await eliminar.run(bloqueId);
    if (resultado.ok) navigate("/bloques", { state: { aviso: "Bloque eliminado correctamente." } });
  }

  async function asociarPrograma(programaId: string) {
    setAsociado(null);
    setDesvinculado(null);
    const resultado = await asociar.run(bloqueId, programaId);
    if (resultado.ok) {
      setAsociado(nombreDe(catalogos.programas, programaId));
      bloque.reload();
    }
  }

  function solicitarDesvinculacion(programaId: string) {
    setAsociado(null);
    setDesvinculado(null);
    asociar.reset();
    desvincular.reset();
    setPendiente({ id: programaId, nombre: nombreDe(catalogos.programas, programaId) });
  }

  function cerrarConfirmacion() {
    if (desvinculando) return;
    setPendiente(null);
    desvincular.reset();
  }

  async function confirmarDesvinculacion() {
    if (!pendiente) return;
    const resultado = await desvincular.run(bloqueId, pendiente.id);
    if (resultado.ok) {
      setDesvinculado(pendiente.nombre);
      setPendiente(null);
      bloque.reload();
    }
  }

  return (
    <section className="module coord-page" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Detalle del bloque</h1>
          <p>Consulta los datos del bloque y los programas donde se puede utilizar.</p>
        </div>
        <div className="header-actions">
          <Link className="btn" to="/bloques">
            ← Volver a los bloques
          </Link>
          {puedeModificar && (
            <Link className="btn btn-primary" to={`/bloques/${bloqueId}/editar`}>
              Editar
            </Link>
          )}
          {puedeModificar && (
            <button
              type="button"
              className="btn"
              onClick={() => {
                eliminar.reset();
                setConfirmarBloque(true);
              }}
            >
              Eliminar bloque
            </button>
          )}
        </div>
      </header>

      {avisoInicial && <SuccessMessage message={avisoInicial} />}
      {asociado && <SuccessMessage message={`Bloque asociado al programa «${asociado}».`} />}
      {desvinculado && (
        <SuccessMessage message={`Bloque desvinculado del programa «${desvinculado}».`} />
      )}
      {asociar.state.status === "error" && <ErrorMessage error={asociar.state.error} />}
      {catalogosQuery.status === "error" && (
        <ErrorMessage error={catalogosQuery.error} onRetry={catalogosQuery.reload} />
      )}

      <QueryContent
        query={bloque}
        onRetry={bloque.reload}
        loadingLabel="Cargando bloque…"
        isEmpty={() => false}
      >
        {(datos) => (
          <BloqueDetalle
            bloque={datos}
            catalogos={catalogos}
            puedeModificar={puedeModificar}
            asociando={asociar.state.status === "loading"}
            onAsociar={asociarPrograma}
            onDesvincular={solicitarDesvinculacion}
            onEstado={bloque.reload}
          />
        )}
      </QueryContent>
      {pendiente && (
        <Modal title="Confirmar desvinculación" onClose={cerrarConfirmacion}>
          <p>
            ¿Deseas desvincular este bloque del programa <strong>{pendiente.nombre}</strong>?
          </p>
          {desvincular.state.status === "error" && <ErrorMessage error={desvincular.state.error} />}
          <div className="form-actions">
            <button
              type="button"
              className="btn"
              onClick={cerrarConfirmacion}
              disabled={desvinculando}
            >
              Cancelar
            </button>
            <button
              type="button"
              className="btn btn-primary"
              onClick={confirmarDesvinculacion}
              disabled={desvinculando}
            >
              {desvinculando ? "Desvinculando…" : "Confirmar desvinculación"}
            </button>
          </div>
        </Modal>
      )}
      {confirmarBloque && (
        <Modal title="Eliminar bloque" onClose={cerrarEliminar}>
          <p>¿Deseas eliminar este bloque? Solo es posible si no tiene registros relacionados.</p>
          {eliminar.state.status === "error" && <ErrorMessage error={eliminar.state.error} />}
          <div className="form-actions">
            <button type="button" className="btn" onClick={cerrarEliminar} disabled={eliminando}>
              Cancelar
            </button>
            <button
              type="button"
              className="btn btn-primary"
              onClick={confirmarEliminar}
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

interface BloqueDetalleProps {
  bloque: Bloque;
  catalogos: Catalogos;
  puedeModificar: boolean;
  asociando: boolean;
  onAsociar: (programaId: string) => void;
  onDesvincular: (programaId: string) => void;
  onEstado: () => void;
}

function BloqueDetalle({
  bloque,
  catalogos,
  puedeModificar,
  asociando,
  onAsociar,
  onDesvincular,
  onEstado,
}: BloqueDetalleProps) {
  const [programaId, setProgramaId] = useState("");
  const disponibles = catalogos.programas.filter(
    (p) => bloque.activo !== false && p.activo !== false && !bloque.programasIds.includes(p.id),
  );
  const estado = bloque.activo !== false ? "Activo" : "Inactivo";
  const puedeDesvincular = (id: string) =>
    puedeModificar && catalogos.programas.some((programa) => programa.id === id);

  return (
    <>
      <dl className="card detail-list">
        <dt>Estado</dt>
        <dd>
          {puedeModificar ? (
            <EstadoEntidad
              id={bloque.id}
              nombre={bloque.descripcion}
              activo={bloque.activo !== false}
              cambiar={cambiarEstadoBloque}
              onSaved={onEstado}
            />
          ) : (
            estado
          )}
        </dd>
        <dt>Descripción</dt>
        <dd>{bloque.descripcion}</dd>
        <dt>Asignatura</dt>
        <dd>{nombreDe(catalogos.asignaturas, bloque.asignaturaId)}</dd>
        <dt>Tipo de actividad</dt>
        <dd>{etiquetaTipoActividad(bloque.tipoActividad)}</dd>
        <dt>Complejidad</dt>
        <dd>{etiquetaNivelComplejidad(bloque.nivelComplejidad)}</dd>
        <dt>Coordinador creador</dt>
        <dd>{nombreDe(catalogos.coordinadores, bloque.coordinadorId)}</dd>
      </dl>

      <section className="module-panel" aria-labelledby="bloque-programas-titulo">
        <h2 id="bloque-programas-titulo">Programas asociados</h2>

        {bloque.programasIds.length === 0 ? (
          <p>Este bloque todavía no está asociado a ningún programa.</p>
        ) : (
          <ul className="program-list">
            {bloque.programasIds.map((id) => (
              <li key={id}>
                <span className="badge badge--coordinador">
                  {nombreDe(catalogos.programas, id)}
                </span>
                {puedeDesvincular(id) && (
                  <button
                    type="button"
                    className="btn"
                    aria-label={`Desvincular de ${nombreDe(catalogos.programas, id)}`}
                    onClick={() => onDesvincular(id)}
                  >
                    Desvincular
                  </button>
                )}
              </li>
            ))}
          </ul>
        )}

        {puedeModificar && bloque.activo === false && (
          <p>Reactiva el bloque para asociarlo a nuevos programas.</p>
        )}
        {puedeModificar && bloque.activo !== false && disponibles.length > 0 && (
          <form
            className="card associate-form associate-form--simple"
            aria-label="Asociar a un programa"
            onSubmit={(event) => {
              event.preventDefault();
              if (programaId) {
                onAsociar(programaId);
                setProgramaId("");
              }
            }}
          >
            <SelectField
              label="Asociar a un programa"
              placeholder="Selecciona un programa"
              value={programaId}
              options={disponibles.map((p) => ({ value: p.id, label: p.nombre }))}
              onChange={setProgramaId}
            />
            <button type="submit" className="btn btn-primary" disabled={!programaId || asociando}>
              {asociando ? "Asociando…" : "Asociar"}
            </button>
          </form>
        )}
        {puedeModificar &&
          bloque.activo !== false &&
          disponibles.length === 0 &&
          catalogos.programas.length > 0 && (
            <p>El bloque ya está asociado a todos los programas.</p>
          )}
      </section>
    </>
  );
}
