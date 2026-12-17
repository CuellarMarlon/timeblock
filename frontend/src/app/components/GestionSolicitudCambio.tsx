import { useCallback, useState, type FormEvent } from "react";
import {
  aprobarSolicitudCambio,
  cambiarApoyoSolicitud,
  cancelarSolicitudCambio,
  listarCoordinadoresApoyo,
  ponerSolicitudEnRevision,
  rechazarSolicitudCambio,
  type SolicitudCambioResponse,
} from "../../api/solicitudesCambio";
import { apiClient } from "../../api/client";
import type { Horario } from "../../api/horarios";
import type { PagedResult } from "../../api/types";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "./ErrorMessage";
import "./GestionSolicitudCambio.css";

type ModoGestion = "coordinador" | "estudiante";
type AccionCoordinador = "aprobar" | "rechazar" | "cancelar";

function FormularioApoyo({
  solicitud,
  onCancel,
  onUpdated,
}: {
  solicitud: SolicitudCambioResponse;
  onCancel: () => void;
  onUpdated: () => void;
}) {
  const cargar = useCallback(
    (signal: AbortSignal) => listarCoordinadoresApoyo(solicitud.horarioOriginalId, signal),
    [solicitud.horarioOriginalId],
  );
  const coordinadores = useApiQuery(cargar);
  const [seleccion, setSeleccion] = useState("");
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<unknown>(null);

  async function enviar(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!seleccion || guardando) return;
    setGuardando(true);
    setError(null);
    try {
      await cambiarApoyoSolicitud(solicitud.id, { coordinadorApoyoId: seleccion });
      onUpdated();
    } catch (fallo) {
      setError(fallo);
    } finally {
      setGuardando(false);
    }
  }

  return (
    <form
      className="solicitud-accion-form"
      onSubmit={enviar}
      aria-label="Gestionar coordinador de apoyo"
    >
      <h4>Coordinador de apoyo</h4>
      {coordinadores.status === "loading" && <p>Cargando coordinadores habilitados…</p>}
      {coordinadores.status === "error" && (
        <ErrorMessage error={coordinadores.error} onRetry={coordinadores.reload} />
      )}
      {coordinadores.status === "success" &&
        (coordinadores.data.length ? (
          <label>
            Selecciona un coordinador
            <select
              value={seleccion}
              onChange={(event) => setSeleccion(event.target.value)}
              required
            >
              <option value="">Selecciona un coordinador</option>
              {coordinadores.data.map((coordinador) => (
                <option key={coordinador.id} value={coordinador.id}>
                  {coordinador.nombre} · {coordinador.especialidad}
                </option>
              ))}
            </select>
          </label>
        ) : (
          <p>No hay coordinadores de apoyo disponibles para este horario.</p>
        ))}
      {error !== null && <ErrorMessage error={error} />}
      <div className="solicitud-accion-form__botones">
        <button className="btn btn-primary" type="submit" disabled={!seleccion || guardando}>
          {guardando ? "Guardando…" : "Guardar apoyo"}
        </button>
        <button className="btn" type="button" onClick={onCancel} disabled={guardando}>
          Volver
        </button>
      </div>
    </form>
  );
}

interface Props {
  solicitud: SolicitudCambioResponse;
  modo: ModoGestion;
  onUpdated: () => void;
}

function FormularioAprobacion({
  solicitud,
  onCancel,
  onUpdated,
}: {
  solicitud: SolicitudCambioResponse;
  onCancel: () => void;
  onUpdated: () => void;
}) {
  const cargarHorarios = useCallback(
    (signal: AbortSignal) =>
      apiClient.get<PagedResult<Horario>>("/api/horarios", {
        query: {
          programaId: solicitud.programaId,
          periodoAcademico: solicitud.periodoAcademico,
          estado: "aprobado",
          page: 1,
          pageSize: 100,
        },
        signal,
      }),
    [solicitud.periodoAcademico, solicitud.programaId],
  );
  const horarios = useApiQuery(cargarHorarios);
  const [horarioNuevoId, setHorarioNuevoId] = useState("");
  const [resultado, setResultado] = useState("");
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<unknown>(null);

  async function enviar(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!horarioNuevoId) return;
    setGuardando(true);
    setError(null);
    try {
      await aprobarSolicitudCambio(solicitud.id, {
        horarioNuevoId,
        ...(resultado.trim() ? { resultado: resultado.trim() } : {}),
      });
      onUpdated();
    } catch (fallo) {
      setError(fallo);
    } finally {
      setGuardando(false);
    }
  }

  const opciones =
    horarios.status === "success"
      ? horarios.data.items.filter(
          (horario) => horario.estado === "aprobado" && horario.id !== solicitud.horarioOriginalId,
        )
      : [];

  return (
    <form className="solicitud-accion-form" onSubmit={enviar} aria-label="Aprobar solicitud">
      <h4>Aprobar cambio de horario</h4>
      <p>Selecciona un horario aprobado del mismo programa y período académico.</p>
      {horarios.status === "loading" && <p>Cargando horarios disponibles…</p>}
      {horarios.status === "error" && (
        <ErrorMessage error={horarios.error} onRetry={horarios.reload} />
      )}
      {horarios.status === "success" &&
        (opciones.length ? (
          <label>
            Horario nuevo
            <select
              required
              value={horarioNuevoId}
              onChange={(event) => setHorarioNuevoId(event.target.value)}
            >
              <option value="">Selecciona un horario</option>
              {opciones.map((horario) => (
                <option key={horario.id} value={horario.id}>
                  {horario.periodoAcademico} · {horario.cantTotalBloques} bloques · {horario.id}
                </option>
              ))}
            </select>
          </label>
        ) : (
          <p>No hay horarios aprobados disponibles para sustituir el horario original.</p>
        ))}
      <label>
        Resultado o indicaciones (opcional)
        <textarea
          maxLength={2000}
          rows={3}
          value={resultado}
          onChange={(event) => setResultado(event.target.value)}
        />
      </label>
      {error !== null && <ErrorMessage error={error} />}
      <div className="solicitud-accion-form__botones">
        <button
          type="submit"
          className="btn btn-primary"
          disabled={guardando || !horarioNuevoId || horarios.status !== "success"}
        >
          {" "}
          {guardando ? "Aprobando…" : "Confirmar aprobación"}
        </button>
        <button type="button" className="btn" onClick={onCancel} disabled={guardando}>
          Volver
        </button>
      </div>
    </form>
  );
}

function FormularioTexto({
  solicitud,
  accion,
  onCancel,
  onUpdated,
}: {
  solicitud: SolicitudCambioResponse;
  accion: Exclude<AccionCoordinador, "aprobar">;
  onCancel: () => void;
  onUpdated: () => void;
}) {
  const [texto, setTexto] = useState("");
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const esRechazo = accion === "rechazar";
  const titulo = esRechazo ? "Rechazar solicitud" : "Cancelar solicitud";
  const etiqueta = esRechazo ? "Motivo del rechazo" : "Motivo de cancelación";

  async function enviar(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const valor = texto.trim();
    if (!valor) return;
    setGuardando(true);
    setError(null);
    try {
      if (esRechazo) await rechazarSolicitudCambio(solicitud.id, { resultado: valor });
      else await cancelarSolicitudCambio(solicitud.id, { motivo: valor });
      onUpdated();
    } catch (fallo) {
      setError(fallo);
    } finally {
      setGuardando(false);
    }
  }

  return (
    <form className="solicitud-accion-form" onSubmit={enviar} aria-label={titulo}>
      <h4>{titulo}</h4>
      <label>
        {etiqueta}
        <textarea
          required
          minLength={1}
          maxLength={2000}
          rows={3}
          value={texto}
          onChange={(event) => setTexto(event.target.value)}
        />
      </label>
      {error !== null && <ErrorMessage error={error} />}
      <div className="solicitud-accion-form__botones">
        <button type="submit" className="btn btn-primary" disabled={guardando || !texto.trim()}>
          {guardando ? "Guardando…" : `Confirmar ${esRechazo ? "rechazo" : "cancelación"}`}
        </button>
        <button type="button" className="btn" onClick={onCancel} disabled={guardando}>
          Volver
        </button>
      </div>
    </form>
  );
}

export function GestionSolicitudCambio({ solicitud, modo, onUpdated }: Props) {
  const [accion, setAccion] = useState<AccionCoordinador | "">("");
  const [confirmarCancelacion, setConfirmarCancelacion] = useState(false);
  const [editarApoyo, setEditarApoyo] = useState(false);
  const [guardando, setGuardando] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const activa = solicitud.estado === "pendiente" || solicitud.estado === "enRevision";

  async function iniciarRevision() {
    setGuardando(true);
    setError(null);
    try {
      await ponerSolicitudEnRevision(solicitud.id);
      onUpdated();
    } catch (fallo) {
      setError(fallo);
    } finally {
      setGuardando(false);
    }
  }

  async function cancelarComoEstudiante() {
    setGuardando(true);
    setError(null);
    try {
      await cancelarSolicitudCambio(solicitud.id);
      onUpdated();
    } catch (fallo) {
      setError(fallo);
    } finally {
      setGuardando(false);
    }
  }

  if (!activa) return null;

  if (modo === "estudiante") {
    return (
      <div className="solicitud-acciones" aria-label="Acciones de la solicitud">
        {error !== null && <ErrorMessage error={error} />}
        {editarApoyo ? (
          <FormularioApoyo
            solicitud={solicitud}
            onCancel={() => setEditarApoyo(false)}
            onUpdated={onUpdated}
          />
        ) : (
          <button type="button" className="btn" onClick={() => setEditarApoyo(true)}>
            {solicitud.coordinadorApoyo
              ? "Cambiar coordinador de apoyo"
              : "Elegir coordinador de apoyo"}
          </button>
        )}
        {!confirmarCancelacion ? (
          <button
            type="button"
            className="btn solicitud-accion-cancelar"
            onClick={() => setConfirmarCancelacion(true)}
          >
            Cancelar solicitud
          </button>
        ) : (
          <div
            className="solicitud-accion-confirmacion"
            role="group"
            aria-label="Confirmar cancelación"
          >
            <p>¿Seguro que deseas cancelar esta solicitud? Esta acción no se puede deshacer.</p>
            <button
              type="button"
              className="btn solicitud-accion-cancelar"
              onClick={cancelarComoEstudiante}
              disabled={guardando}
            >
              {guardando ? "Cancelando…" : "Sí, cancelar solicitud"}
            </button>
            <button
              type="button"
              className="btn"
              onClick={() => setConfirmarCancelacion(false)}
              disabled={guardando}
            >
              Conservar solicitud
            </button>
          </div>
        )}
      </div>
    );
  }

  return (
    <div className="solicitud-acciones" aria-label="Acciones del coordinador">
      {error !== null && <ErrorMessage error={error} />}
      {!accion && (
        <div className="solicitud-acciones__botones">
          {solicitud.estado === "pendiente" && (
            <button
              type="button"
              className="btn btn-primary"
              onClick={iniciarRevision}
              disabled={guardando}
            >
              {guardando ? "Actualizando…" : "Iniciar revisión"}
            </button>
          )}
          <button type="button" className="btn btn-primary" onClick={() => setAccion("aprobar")}>
            Aprobar
          </button>
          <button type="button" className="btn" onClick={() => setAccion("rechazar")}>
            Rechazar
          </button>
          <button
            type="button"
            className="btn solicitud-accion-cancelar"
            onClick={() => setAccion("cancelar")}
          >
            Cancelar como coordinador
          </button>
        </div>
      )}
      {accion === "aprobar" && (
        <FormularioAprobacion
          solicitud={solicitud}
          onCancel={() => setAccion("")}
          onUpdated={onUpdated}
        />
      )}
      {(accion === "rechazar" || accion === "cancelar") && (
        <FormularioTexto
          solicitud={solicitud}
          accion={accion}
          onCancel={() => setAccion("")}
          onUpdated={onUpdated}
        />
      )}
    </div>
  );
}
