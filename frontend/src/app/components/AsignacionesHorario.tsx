import { useCallback, useMemo, useState, type SyntheticEvent } from "react";
import { X } from "lucide-react";
import {
  asignarHorario,
  cerrarAsignacion,
  listarAsignacionesDeHorario,
  type ResumenAsignacion,
} from "../../api/asignaciones";
import { listarMatriculasDePrograma } from "../../api/enrollments";
import { listarPersonas } from "../../api/persons";
import type { Horario } from "../../api/horarios";
import type { Sesion } from "../../api/sesion";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { formatearFechaHora } from "../format";
import { ErrorMessage } from "./ErrorMessage";
import { QueryContent } from "./QueryContent";
import { SuccessMessage } from "./SuccessMessage";

const MAX_PAGE_SIZE = 100;

interface AsignacionesHorarioProps {
  horario: Horario;
  sesion: Sesion;
}

/**
 * Asignación de un horario aprobado a estudiantes matriculados, y cierre de
 * asignaciones. Solo la ve el coordinador; la API comprueba programa y alcance.
 */
export function AsignacionesHorario({ horario, sesion }: AsignacionesHorarioProps) {
  const [refreshKey, setRefreshKey] = useState(0);
  const [seleccion, setSeleccion] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [resumen, setResumen] = useState<ResumenAsignacion | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [cerrando, setCerrando] = useState<string | null>(null);
  const asignar = useApiMutation(asignarHorario);
  const cerrar = useApiMutation(cerrarAsignacion);

  const cargarAsignaciones = useCallback(
    (signal: AbortSignal) => {
      void refreshKey;
      return listarAsignacionesDeHorario(
        horario.id,
        {},
        { page: 1, pageSize: MAX_PAGE_SIZE },
        signal,
      );
    },
    [horario.id, refreshKey],
  );
  const asignaciones = useApiQuery(cargarAsignaciones);

  const cargarMatriculas = useCallback(
    (signal: AbortSignal) =>
      listarMatriculasDePrograma(horario.programaId, { page: 1, pageSize: MAX_PAGE_SIZE }, signal),
    [horario.programaId],
  );
  const matriculas = useApiQuery(cargarMatriculas);

  const cargarEstudiantes = useCallback(
    (signal: AbortSignal) =>
      listarPersonas({ tipoPerfil: "estudiante", page: 1, pageSize: MAX_PAGE_SIZE }, signal),
    [],
  );
  const estudiantes = useApiQuery(cargarEstudiantes);

  const nombres = useMemo(
    () =>
      new Map(
        estudiantes.status === "success" ? estudiantes.data.items.map((p) => [p.id, p.nombre]) : [],
      ),
    [estudiantes],
  );
  const nombreDe = (id: string) => nombres.get(id) ?? "Estudiante desconocido";

  const vigentes = useMemo(
    () =>
      new Set(
        asignaciones.status === "success"
          ? asignaciones.data.items.filter((a) => a.vigente).map((a) => a.estudianteId)
          : [],
      ),
    [asignaciones],
  );

  // Matriculados en el programa que todavía no tienen una asignación vigente a este horario.
  const candidatos =
    matriculas.status === "success"
      ? matriculas.data.items.filter((m) => !vigentes.has(m.estudianteId))
      : [];

  function alternar(id: string) {
    setSeleccion((actual) =>
      actual.includes(id) ? actual.filter((x) => x !== id) : [...actual, id],
    );
  }

  async function enviar(event: SyntheticEvent) {
    event.preventDefault();
    setAviso(null);
    if (seleccion.length === 0) {
      setError("Selecciona al menos un estudiante.");
      return;
    }
    setError(null);

    const resultado = await asignar.run(horario.id, sesion.personaId ?? "", seleccion);
    if (resultado.ok) {
      setResumen(resultado.data);
      setSeleccion([]);
      setRefreshKey((k) => k + 1);
    }
  }

  async function confirmarCierre(estudianteId: string) {
    const resultado = await cerrar.run(horario.id, estudianteId);
    setCerrando(null);
    if (resultado.ok) {
      setAviso(`Asignación de ${nombreDe(estudianteId)} cerrada.`);
      setResumen(null);
      setRefreshKey((k) => k + 1);
    }
  }

  return (
    <section className="module-panel" aria-labelledby="asignaciones-titulo">
      <h2 id="asignaciones-titulo">Asignaciones a estudiantes</h2>

      {aviso && <SuccessMessage message={aviso} />}

      <form className="module-form card form-card" onSubmit={enviar} noValidate>
        <fieldset className="fieldset--plano">
          <legend>Asignar a estudiantes matriculados</legend>

          <QueryContent
            query={matriculas}
            onRetry={matriculas.reload}
            loadingLabel="Cargando estudiantes matriculados…"
            emptyMessage="Este programa no tiene estudiantes matriculados."
          >
            {() =>
              candidatos.length === 0 ? (
                <p role="status">Todos los matriculados ya tienen este horario asignado.</p>
              ) : (
                <ul className="plain-list">
                  {candidatos.map((m) => (
                    <li key={m.estudianteId}>
                      <label className="check">
                        <input
                          type="checkbox"
                          checked={seleccion.includes(m.estudianteId)}
                          onChange={() => alternar(m.estudianteId)}
                        />
                        {nombreDe(m.estudianteId)}
                      </label>
                    </li>
                  ))}
                </ul>
              )
            }
          </QueryContent>
        </fieldset>

        {error && <p className="field-error">{error}</p>}
        {asignar.state.status === "error" && <ErrorMessage error={asignar.state.error} />}

        <div className="form-actions">
          <button
            type="submit"
            className="btn btn-primary"
            disabled={asignar.state.status === "loading"}
          >
            {asignar.state.status === "loading" ? "Asignando…" : "Asignar horario"}
          </button>
        </div>
      </form>

      {resumen && (
        <div className="card form-card" role="status" aria-label="Resultado de la asignación">
          <p>
            Asignados: {resumen.asignados}. Rechazados: {resumen.rechazados}.
          </p>
          <ul className="plain-list">
            {resumen.resultados.map((r) => (
              <li key={r.estudianteId}>
                {nombreDe(r.estudianteId)}:{" "}
                {r.asignado ? "asignado" : `no asignado. ${r.motivo ?? ""}`}
              </li>
            ))}
          </ul>
        </div>
      )}

      <QueryContent
        query={asignaciones}
        onRetry={asignaciones.reload}
        loadingLabel="Cargando asignaciones…"
        emptyMessage="Este horario todavía no está asignado a ningún estudiante."
      >
        {(pagina) => (
          <div className="card">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Estudiante</th>
                  <th scope="col">Asignado</th>
                  <th scope="col">Fin</th>
                  <th scope="col">Estado</th>
                  <th scope="col">
                    <span className="visually-hidden">Acciones</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {pagina.items.map((a) => (
                  <tr key={`${a.estudianteId}-${a.fechaAsignacion}`}>
                    <td>{nombreDe(a.estudianteId)}</td>
                    <td>{formatearFechaHora(a.fechaAsignacion)}</td>
                    <td>{a.fechaFinAsignacion ? formatearFechaHora(a.fechaFinAsignacion) : "—"}</td>
                    <td>{a.vigente ? "Vigente" : "Cerrada"}</td>
                    <td className="cell-actions">
                      {a.fechaFinAsignacion === null &&
                        (cerrando === a.estudianteId ? (
                          <>
                            <button
                              type="button"
                              className="btn btn-primary"
                              disabled={cerrar.state.status === "loading"}
                              onClick={() => confirmarCierre(a.estudianteId)}
                            >
                              Confirmar cierre
                            </button>
                            <button type="button" className="btn" onClick={() => setCerrando(null)}>
                              No
                            </button>
                          </>
                        ) : (
                          <button
                            type="button"
                            className="btn-icon table-action"
                            aria-label={`Cerrar la asignación de ${nombreDe(a.estudianteId)}`}
                            title="Cerrar asignación"
                            onClick={() => setCerrando(a.estudianteId)}
                          >
                            <X aria-hidden="true" />
                          </button>
                        ))}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </QueryContent>

      {cerrar.state.status === "error" && <ErrorMessage error={cerrar.state.error} />}
    </section>
  );
}
