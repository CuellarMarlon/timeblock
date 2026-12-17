import { useCallback, useState, type FormEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { listarBloques, type Bloque } from "../../api/bloques";
import { cargarCatalogos, nombreDe, type Catalogos } from "../../api/catalogos";
import { ApiError } from "../../api/errors";
import { corregirHorario, type ImparticionCorregida } from "../../api/generacion";
import { obtenerHorario, type Horario } from "../../api/horarios";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { QueryContent } from "../components/QueryContent";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { useSesionActual } from "../useSesionActual";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

interface DatosCorreccion {
  horario: Horario;
  candidatos: Bloque[];
  catalogos: Catalogos;
}

async function cargarDatos(id: string, signal: AbortSignal): Promise<DatosCorreccion> {
  const [horario, catalogos] = await Promise.all([
    obtenerHorario(id, signal),
    cargarCatalogos(signal),
  ]);
  const candidatos: Bloque[] = [];
  for (let page = 1; ; page += 1) {
    const resultado = await listarBloques(
      { programaId: horario.programaId },
      { page, pageSize: 100 },
      signal,
    );
    candidatos.push(...resultado.items.filter((bloque) => bloque.activo !== false));
    if (resultado.items.length === 0 || page * resultado.pageSize >= resultado.totalItems) break;
  }
  return { horario, candidatos, catalogos };
}

export function HorarioCorregirPage() {
  const { horarioId = "" } = useParams();
  const cargar = useCallback((signal: AbortSignal) => cargarDatos(horarioId, signal), [horarioId]);
  const datos = useApiQuery(cargar);
  const sesion = useSesionActual();

  return (
    <section className="module coord-page">
      <header className="page-header">
        <div>
          <h1>Corregir horario</h1>
          <p>Cambia las clases necesarias y guarda todos los cambios juntos.</p>
        </div>
        <Link className="btn" to={`/horarios/${horarioId}`}>
          Volver al horario
        </Link>
      </header>
      <QueryContent
        query={datos}
        onRetry={datos.reload}
        loadingLabel="Cargando programación…"
        isEmpty={() => false}
      >
        {(resultado) => {
          if (sesion.status === "loading")
            return <LoadingIndicator label="Comprobando permisos…" />;
          if (sesion.status === "error") return <ErrorMessage error={sesion.error} />;
          if (
            sesion.data.rol !== "coordinador" ||
            sesion.data.personaId !== resultado.horario.coordinadorId
          )
            return <ErrorMessage error={new ApiError(403)} />;
          return <CorreccionForm key={resultado.horario.id} {...resultado} />;
        }}
      </QueryContent>
    </section>
  );
}

function CorreccionForm({ horario, candidatos, catalogos }: DatosCorreccion) {
  const navigate = useNavigate();
  const [clases, setClases] = useState(() => horario.bloques.map((bloque) => ({ ...bloque })));
  const [error, setError] = useState<string | null>(null);
  const guardar = useApiMutation(corregirHorario);

  async function enviar(event: FormEvent) {
    event.preventDefault();
    if (
      clases.length === 0 ||
      clases.some((c) => !c.fecha || !c.horaInicio || !c.horaFin || !c.aulaId)
    ) {
      setError("Todas las clases deben tener fecha, hora y aula antes de corregir el horario.");
      return;
    }
    setError(null);
    const imparticiones: ImparticionCorregida[] = clases.map((c) => ({
      bloqueId: c.bloqueId,
      fecha: c.fecha,
      horaInicio: c.horaInicio!,
      horaFin: c.horaFin!,
      aulaId: c.aulaId!,
    }));
    const resultado = await guardar.run(horario.id, imparticiones);
    if (resultado.ok)
      navigate(`/horarios/${horario.id}`, { state: { aviso: "Horario corregido correctamente." } });
  }

  return (
    <form
      className="module-form card form-card"
      onSubmit={enviar}
      aria-label="Corregir programación"
    >
      <p>
        Solo puedes sustituir un bloque por otro de la misma asignatura. El servidor valida el
        resultado completo.
      </p>
      <div className="coord-table-scroll" tabIndex={0} role="region" aria-label="Clases a corregir">
        <table className="table">
          <thead>
            <tr>
              <th>Fecha</th>
              <th>Hora</th>
              <th>Asignatura</th>
              <th>Bloque</th>
            </tr>
          </thead>
          <tbody>
            {clases.map((clase, indice) => {
              const original = horario.bloques[indice];
              const opciones = candidatos.filter((b) => b.asignaturaId === original.asignaturaId);
              return (
                <tr key={`${original.bloqueId}-${original.fecha}`}>
                  <td>
                    <input
                      type="date"
                      aria-label={`Fecha de la clase ${indice + 1}`}
                      value={clase.fecha}
                      onChange={(e) =>
                        setClases((actuales) =>
                          actuales.map((c, i) =>
                            i === indice ? { ...c, fecha: e.target.value } : c,
                          ),
                        )
                      }
                    />
                  </td>
                  <td>
                    {clase.horaInicio?.slice(0, 5)}–{clase.horaFin?.slice(0, 5)}
                  </td>
                  <td>{nombreDe(catalogos.asignaturas, original.asignaturaId)}</td>
                  <td>
                    <select
                      aria-label={`Bloque de la clase ${indice + 1}`}
                      value={clase.bloqueId}
                      onChange={(e) =>
                        setClases((actuales) =>
                          actuales.map((c, i) =>
                            i === indice ? { ...c, bloqueId: e.target.value } : c,
                          ),
                        )
                      }
                    >
                      {!opciones.some((b) => b.id === original.bloqueId) && (
                        <option value={original.bloqueId}>{original.descripcion}</option>
                      )}
                      {opciones.map((b) => (
                        <option key={b.id} value={b.id}>
                          {b.descripcion}
                        </option>
                      ))}
                    </select>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {error && (
        <p className="field-error" role="alert">
          {error}
        </p>
      )}
      {guardar.state.status === "error" && <ErrorMessage error={guardar.state.error} />}
      <div className="form-actions">
        <Link className="btn" to={`/horarios/${horario.id}`}>
          Cancelar
        </Link>
        <button
          type="submit"
          className="btn btn-primary"
          disabled={guardar.state.status === "loading"}
        >
          {guardar.state.status === "loading" ? "Guardando…" : "Guardar cambios"}
        </button>
      </div>
    </form>
  );
}
