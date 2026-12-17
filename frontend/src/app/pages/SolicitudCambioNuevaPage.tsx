import { useCallback, useId, useState, type FormEvent } from "react";
import { ArrowRight, FilePlus2 } from "lucide-react";
import { Link, useNavigate } from "react-router-dom";
import { listarAsignacionesEstudiante } from "../../api/asignaciones";
import {
  crearSolicitudCambio,
  listarCoordinadoresApoyo,
  type CoordinadorApoyoResponse,
} from "../../api/solicitudesCambio";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { QueryContent } from "../components/QueryContent";
import { useSesionActual } from "../useSesionActual";
import "./SolicitudCambioNuevaPage.css";
import "./EstudianteRedesign.css";

const PAGE_SIZE = 100;

export function SolicitudCambioNuevaPage() {
  const navigate = useNavigate();
  const motivoAyudaId = useId();
  const sesion = useSesionActual();
  const esEstudiante = sesion.status === "success" && sesion.data.rol === "estudiante";
  const estudianteId = esEstudiante ? sesion.data.personaId : null;
  const [horarioId, setHorarioId] = useState("");
  const [coordinadorApoyoId, setCoordinadorApoyoId] = useState("");
  const [motivo, setMotivo] = useState("");
  const [errorMotivo, setErrorMotivo] = useState("");
  const mutation = useApiMutation(crearSolicitudCambio);

  const cargarAsignaciones = useCallback(
    (signal: AbortSignal) =>
      esEstudiante && estudianteId
        ? listarAsignacionesEstudiante(estudianteId, true, { page: 1, pageSize: PAGE_SIZE }, signal)
        : Promise.resolve({ items: [], page: 1, pageSize: PAGE_SIZE, totalItems: 0 }),
    [esEstudiante, estudianteId],
  );
  const asignaciones = useApiQuery(cargarAsignaciones);

  const cargarCoordinadores = useCallback(
    (signal: AbortSignal): Promise<CoordinadorApoyoResponse[]> =>
      horarioId ? listarCoordinadoresApoyo(horarioId, signal) : Promise.resolve([]),
    [horarioId],
  );
  const coordinadores = useApiQuery(cargarCoordinadores);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const texto = motivo.trim();
    if (!horarioId) return;
    if (!texto) {
      setErrorMotivo("Escribe el motivo de la solicitud.");
      return;
    }
    if (texto.length > 2000) {
      setErrorMotivo("El motivo no puede superar los 2000 caracteres.");
      return;
    }
    setErrorMotivo("");
    const resultado = await mutation.run({
      horarioOriginalId: horarioId,
      motivo: texto,
      ...(coordinadorApoyoId ? { coordinadorApoyoId } : {}),
    });
    if (resultado.ok) navigate("/solicitudes-cambio");
  }

  if (sesion.status === "loading") return <p className="solicitud-estado">Comprobando sesión…</p>;
  if (sesion.status === "error")
    return (
      <section className="module">
        <ErrorMessage error={sesion.error} onRetry={sesion.reload} />
      </section>
    );
  if (sesion.data.rol !== "estudiante" || !estudianteId) {
    return (
      <section className="module">
        <div className="solicitud-denegado">
          <h1>Acceso no disponible</h1>
          <p>Esta pantalla está disponible únicamente para estudiantes.</p>
        </div>
      </section>
    );
  }

  return (
    <section
      className="module solicitud-nueva estudiante-redesign"
      aria-labelledby="solicitud-nueva-titulo"
    >
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <FilePlus2 size={24} />
        </span>
        <div>
          <p className="solicitud-eyebrow">GESTIÓN ACADÉMICA</p>
          <h1 id="solicitud-nueva-titulo">Solicitar cambio de horario</h1>
          <p>Selecciona uno de tus horarios vigentes y explica por qué necesitas cambiarlo.</p>
        </div>
        <Link className="btn" to="/">
          Volver al inicio
        </Link>
      </header>

      <div className="solicitud-nueva-grid">
        <aside className="solicitud-info-card">
          <span className="solicitud-info-icon" aria-hidden="true">
            <FilePlus2 size={22} />
          </span>
          <h2>Antes de enviar</h2>
          <p>
            La solicitud será revisada por el coordinador correspondiente. Puedes proponer un
            coordinador de apoyo o dejar esa elección para después.
          </p>
          <ul>
            <li>Solo puedes solicitar cambios de horarios que tengas asignados actualmente.</li>
            <li>Explica claramente el motivo de tu solicitud.</li>
            <li>No puedes mantener dos solicitudes activas para el mismo horario.</li>
          </ul>
        </aside>

        <div className="solicitud-form-card">
          <div className="solicitud-form-heading">
            <span>01 / NUEVA SOLICITUD</span>
            <h2>Datos de la solicitud</h2>
            <p>Los campos marcados son necesarios para registrar tu solicitud.</p>
          </div>
          <QueryContent
            query={asignaciones}
            onRetry={asignaciones.reload}
            loadingLabel="Cargando tus horarios vigentes…"
            emptyMessage="No tienes horarios vigentes disponibles para solicitar un cambio."
          >
            {(pagina) => (
              <form className="solicitud-form" onSubmit={handleSubmit}>
                <label>
                  Horario que deseas cambiar
                  <select
                    value={horarioId}
                    required
                    onChange={(event) => {
                      setHorarioId(event.target.value);
                      setCoordinadorApoyoId("");
                    }}
                  >
                    <option value="">Selecciona un horario vigente</option>
                    {pagina.items.map((asignacion) => (
                      <option
                        key={`${asignacion.horarioId}-${asignacion.fechaAsignacion}`}
                        value={asignacion.horarioId}
                      >
                        {asignacion.programaNombre ??
                          `Programa ${asignacion.programaId.slice(0, 8)}`}{" "}
                        · {asignacion.periodoAcademico} · Horario {asignacion.horarioId.slice(0, 8)}
                      </option>
                    ))}
                  </select>
                  <small>Se muestran tus asignaciones abiertas según el registro académico.</small>
                </label>

                {horarioId && (
                  <label>
                    Coordinador de apoyo <span className="solicitud-opcional">Opcional</span>
                    <select
                      value={coordinadorApoyoId}
                      onChange={(event) => setCoordinadorApoyoId(event.target.value)}
                      disabled={coordinadores.status !== "success"}
                    >
                      <option value="">Elegirlo más adelante</option>
                      {coordinadores.status === "success" &&
                        coordinadores.data.map((coordinador) => (
                          <option key={coordinador.id} value={coordinador.id}>
                            {coordinador.nombre} · {coordinador.especialidad}
                          </option>
                        ))}
                    </select>
                    {coordinadores.status === "loading" && (
                      <small>Buscando coordinadores habilitados…</small>
                    )}
                    {coordinadores.status === "error" && (
                      <small>No se pudo cargar la lista. Puedes continuar sin elegir apoyo.</small>
                    )}
                  </label>
                )}

                <label>
                  Motivo de la solicitud
                  <textarea
                    value={motivo}
                    onChange={(event) => {
                      setMotivo(event.target.value);
                      if (errorMotivo) setErrorMotivo("");
                    }}
                    rows={6}
                    maxLength={2000}
                    placeholder="Describe las razones por las que necesitas cambiar este horario…"
                    aria-invalid={Boolean(errorMotivo)}
                    aria-describedby={motivoAyudaId}
                  />
                  <span className="solicitud-textarea-footer">
                    {errorMotivo ? (
                      <small id={motivoAyudaId} role="alert">
                        {errorMotivo}
                      </small>
                    ) : (
                      <small id={motivoAyudaId}>Máximo 2000 caracteres.</small>
                    )}
                    <small>{motivo.length}/2000</small>
                  </span>
                </label>

                {mutation.state.status === "error" && <ErrorMessage error={mutation.state.error} />}

                <div className="solicitud-form-actions">
                  <Link className="btn" to="/">
                    Cancelar
                  </Link>
                  <button
                    className="btn btn-primary"
                    type="submit"
                    disabled={!horarioId || mutation.state.status === "loading"}
                  >
                    {mutation.state.status === "loading"
                      ? "Enviando solicitud…"
                      : "Enviar solicitud"}
                    <ArrowRight size={17} aria-hidden="true" />
                  </button>
                </div>
              </form>
            )}
          </QueryContent>
        </div>
      </div>
    </section>
  );
}
