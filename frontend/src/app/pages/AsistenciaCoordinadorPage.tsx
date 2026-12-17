import { useCallback, useId, useState } from "react";
import { ClipboardCheck, Save } from "lucide-react";
import { ApiError } from "../../api/errors";
import { listarAsistenciaImparticion, registrarAsistencia } from "../../api/asistencias";
import { listarHorarios } from "../../api/horarios";
import type { AsistenciaEstudiante } from "../../api/asistencias";
import { useApiQuery } from "../../api/useApiQuery";
import { EstadoAsistenciaBadge } from "../../features/asistencia/EstadoAsistenciaBadge";
import "../../features/asistencia/estadoAsistencia.css";
import {
  ESTADOS_ASISTENCIA,
  ETIQUETAS_ESTADO,
  resumirAsistencia,
  type EstadoAsistencia,
} from "../../features/asistencia/estadoAsistencia";
import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { useSesionActual } from "../useSesionActual";
import "./AsistenciaPage.css";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./EstudianteRedesign.css";

const PAGE_SIZE = 100;

function claveImparticion(bloqueId: string, fecha: string) {
  return `${bloqueId}|${fecha}`;
}

export function AsistenciaCoordinadorPage() {
  const headingId = useId();
  const sesion = useSesionActual();
  const rolSesion = sesion.status === "success" ? sesion.data.rol : null;
  const [horarioId, setHorarioId] = useState("");
  const [imparticion, setImparticion] = useState("");
  const [page, setPage] = useState(1);
  const [estados, setEstados] = useState<Record<string, EstadoAsistencia | "">>({});
  const [guardando, setGuardando] = useState<string[]>([]);
  const [erroresFila, setErroresFila] = useState<Record<string, unknown>>({});
  const [mensajeExito, setMensajeExito] = useState("");

  const horariosLoad = useCallback(
    (signal: AbortSignal) =>
      sesion.status === "success" && rolSesion === "coordinador"
        ? listarHorarios({}, { page: 1, pageSize: PAGE_SIZE }, signal)
        : Promise.resolve({ items: [], page: 1, pageSize: PAGE_SIZE, totalItems: 0 }),
    [sesion.status, rolSesion],
  );
  const horarios = useApiQuery(horariosLoad);
  const horario =
    horarios.status === "success"
      ? (horarios.data.items.find((item) => item.id === horarioId) ?? horarios.data.items[0])
      : undefined;
  const bloques = horario?.bloques ?? [];
  const bloqueSeleccionado =
    bloques.find((bloque) => claveImparticion(bloque.bloqueId, bloque.fecha) === imparticion) ??
    bloques[0];
  const consulta =
    horario && bloqueSeleccionado
      ? {
          horarioId: horario.id,
          bloqueId: bloqueSeleccionado.bloqueId,
          fecha: bloqueSeleccionado.fecha,
        }
      : null;

  const consultaHorarioId = consulta?.horarioId;
  const consultaBloqueId = consulta?.bloqueId;
  const consultaFecha = consulta?.fecha;
  const asistenciaLoad = useCallback(
    (signal: AbortSignal) =>
      consultaHorarioId && consultaBloqueId && consultaFecha
        ? listarAsistenciaImparticion(
            { horarioId: consultaHorarioId, bloqueId: consultaBloqueId, fecha: consultaFecha },
            { page, pageSize: PAGE_SIZE },
            signal,
          )
        : Promise.resolve({ items: [], page: 1, pageSize: PAGE_SIZE, totalItems: 0 }),
    [consultaHorarioId, consultaBloqueId, consultaFecha, page],
  );
  const asistencia = useApiQuery(asistenciaLoad);

  async function guardar(item: AsistenciaEstudiante) {
    if (!consulta) return;
    const estado = estados[item.estudianteId] ?? item.estado ?? "";
    if (!estado || guardando.includes(item.estudianteId)) return;

    setGuardando((actuales) => [...actuales, item.estudianteId]);
    setErroresFila((actuales) => ({ ...actuales, [item.estudianteId]: undefined }));
    setMensajeExito("");

    try {
      await registrarAsistencia(consulta, item.estudianteId, estado);
      setEstados((actuales) => ({ ...actuales, [item.estudianteId]: estado }));
      setMensajeExito(`Asistencia de ${item.nombreEstudiante} guardada correctamente.`);
      asistencia.reload();
    } catch (error) {
      setErroresFila((actuales) => ({ ...actuales, [item.estudianteId]: error }));
    } finally {
      setGuardando((actuales) => actuales.filter((id) => id !== item.estudianteId));
    }
  }

  if (sesion.status === "loading") {
    return <LoadingIndicator label="Comprobando permisos…" />;
  }
  if (sesion.status === "error") {
    return <ErrorMessage error={sesion.error} />;
  }
  if (sesion.data.rol !== "coordinador") {
    return <ErrorMessage error={new ApiError(403)} />;
  }

  const resumen = asistencia.status === "success" ? resumirAsistencia(asistencia.data.items) : null;

  return (
    <section className="module asistencia-page estudiante-redesign" aria-labelledby={headingId}>
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <ClipboardCheck size={24} />
        </span>
        <div>
          <h1 id={headingId}>Registrar asistencia</h1>
          <p>Selecciona una impartición para pasar lista y corregir registros.</p>
        </div>
      </header>

      <div className="card asistencia-filtros">
        <label className="field">
          <span>Horario</span>
          <select
            aria-label="Horario"
            value={horario?.id ?? ""}
            onChange={(event) => {
              setHorarioId(event.target.value);
              setImparticion("");
              setPage(1);
              setEstados({});
              setErroresFila({});
              setMensajeExito("");
            }}
            disabled={horarios.status !== "success" || horarios.data.items.length === 0}
          >
            {horarios.status === "success" && horarios.data.items.length === 0 && (
              <option value="">No hay horarios disponibles</option>
            )}
            {horarios.status === "success" &&
              horarios.data.items.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.programaId.slice(0, 8)} · {item.periodoAcademico} · {item.id.slice(0, 8)}
                </option>
              ))}
          </select>
        </label>

        <label className="field">
          <span>Bloque e impartición</span>
          <select
            aria-label="Bloque e impartición"
            value={
              bloqueSeleccionado
                ? claveImparticion(bloqueSeleccionado.bloqueId, bloqueSeleccionado.fecha)
                : ""
            }
            onChange={(event) => {
              setImparticion(event.target.value);
              setPage(1);
              setEstados({});
              setErroresFila({});
              setMensajeExito("");
            }}
            disabled={bloques.length === 0}
          >
            {bloques.length === 0 && <option value="">El horario no tiene imparticiones</option>}
            {bloques.map((bloque) => (
              <option
                key={claveImparticion(bloque.bloqueId, bloque.fecha)}
                value={claveImparticion(bloque.bloqueId, bloque.fecha)}
              >
                {bloque.descripcion} · {bloque.fecha}
              </option>
            ))}
          </select>
        </label>
      </div>

      {horarios.status === "error" && (
        <ErrorMessage error={horarios.error} onRetry={horarios.reload} />
      )}
      {horarios.status === "loading" && <LoadingIndicator label="Cargando horarios…" />}
      {horarios.status === "success" && horarios.data.items.length === 0 && (
        <p className="feedback feedback--empty" role="status">
          No tienes horarios disponibles para registrar asistencia.
        </p>
      )}
      {horario && bloques.length === 0 && (
        <p className="feedback feedback--empty" role="status">
          Este horario todavía no contiene imparticiones.
        </p>
      )}

      {consulta && (
        <>
          {resumen && (
            <>
              <p className="estudiante-applied">Resumen de los estudiantes de esta página.</p>
              <div className="asistencia-resumen" aria-label="Resumen de asistencia">
                <div className="asistencia-resumen__item">
                  <span>Estudiantes</span>
                  <strong>{resumen.total}</strong>
                </div>
                <div className="asistencia-resumen__item">
                  <span>Presentes</span>
                  <strong>{resumen.porEstado.presente}</strong>
                </div>
                <div className="asistencia-resumen__item">
                  <span>Ausentes</span>
                  <strong>{resumen.porEstado.ausente}</strong>
                </div>
                <div className="asistencia-resumen__item">
                  <span>Sin registrar</span>
                  <strong>{resumen.sinRegistro}</strong>
                </div>
              </div>
            </>
          )}

          {mensajeExito && (
            <p className="notice" role="status">
              {mensajeExito}
            </p>
          )}

          <QueryContent
            query={asistencia}
            onRetry={asistencia.reload}
            loadingLabel="Cargando lista de estudiantes…"
            emptyMessage="No hay estudiantes con asignación vigente para esta impartición."
          >
            {(pagina) => (
              <div className="card">
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Estudiante</th>
                      <th scope="col">Estado actual</th>
                      <th scope="col">Nuevo estado</th>
                      <th scope="col">
                        <span className="visually-hidden">Acciones</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagina.items.map((item) => {
                      const estado = estados[item.estudianteId] ?? item.estado ?? "";
                      const estaGuardando = guardando.includes(item.estudianteId);
                      const error = erroresFila[item.estudianteId];
                      const sinCambios = estado === item.estado;
                      const etiqueta = estaGuardando
                        ? "Guardando…"
                        : item.estado
                          ? "Actualizar"
                          : "Registrar";
                      return (
                        <tr key={item.estudianteId}>
                          <td>
                            <strong>{item.nombreEstudiante}</strong>
                            <small className="asistencia-id">{item.estudianteId}</small>
                          </td>
                          <td>
                            <EstadoAsistenciaBadge estado={item.estado} />
                          </td>
                          <td>
                            <select
                              aria-label={`Estado para ${item.nombreEstudiante}`}
                              value={estado}
                              onChange={(event) => {
                                setEstados((actuales) => ({
                                  ...actuales,
                                  [item.estudianteId]: event.target.value as EstadoAsistencia | "",
                                }));
                                setErroresFila((actuales) => ({
                                  ...actuales,
                                  [item.estudianteId]: undefined,
                                }));
                              }}
                              disabled={estaGuardando}
                            >
                              <option value="">Seleccionar estado</option>
                              {ESTADOS_ASISTENCIA.map((valor) => (
                                <option key={valor} value={valor}>
                                  {ETIQUETAS_ESTADO[valor]}
                                </option>
                              ))}
                            </select>
                            {error !== undefined && error !== null && (
                              <ErrorMessage error={error} />
                            )}
                          </td>
                          <td className="cell-actions">
                            <button
                              type="button"
                              className="btn-icon table-action"
                              title={etiqueta}
                              aria-label={etiqueta}
                              disabled={!estado || sinCambios || estaGuardando}
                              onClick={() => void guardar(item)}
                            >
                              <Save aria-hidden="true" />
                            </button>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
                <Pagination
                  label="Paginación de asistencia"
                  page={pagina.page}
                  pageSize={pagina.pageSize}
                  totalItems={pagina.totalItems}
                  onPageChange={setPage}
                />
              </div>
            )}
          </QueryContent>
        </>
      )}
    </section>
  );
}
