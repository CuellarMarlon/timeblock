import { useCallback, useId, useState, type FormEvent } from "react";
import { ClipboardCheck, Search } from "lucide-react";
import {
  listarAsistenciaImparticion,
  listarAsistencias,
  obtenerAsistenciaImparticion,
  type Asistencia,
  type AsistenciaConsulta,
  type AsistenciaEstudiante,
  type FiltrosAsistencia,
} from "../../api/asistencias";
import { ApiError } from "../../api/errors";
import { listarAsignacionesDeEstudiante } from "../../api/asignaciones";
import type { PagedResult } from "../../api/types";
import { useApiQuery } from "../../api/useApiQuery";
import { EstadoAsistenciaBadge } from "../../features/asistencia/EstadoAsistenciaBadge";
import "../../features/asistencia/estadoAsistencia.css";
import {
  ESTADOS_ASISTENCIA,
  ETIQUETAS_ESTADO,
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
type PerfilConsulta = "estudiante" | "jefeDepartamento";
type ResultadoConsulta =
  | { tipo: "estudiante"; registro: AsistenciaConsulta }
  | { tipo: "imparticion"; pagina: PagedResult<AsistenciaEstudiante> }
  | { tipo: "historial"; pagina: PagedResult<Asistencia> };

interface FiltrosFormulario {
  estudianteId: string;
  horarioId: string;
  bloqueId: string;
  fecha: string;
  desde: string;
  hasta: string;
  estado: EstadoAsistencia | "";
}

const FILTROS_VACIOS: FiltrosFormulario = {
  estudianteId: "",
  horarioId: "",
  bloqueId: "",
  fecha: "",
  desde: "",
  hasta: "",
  estado: "",
};

function convertirFiltros(filtros: FiltrosFormulario): FiltrosAsistencia {
  return {
    estudianteId: filtros.estudianteId.trim() || undefined,
    horarioId: filtros.horarioId.trim() || undefined,
    bloqueId: filtros.bloqueId.trim() || undefined,
    fecha: filtros.fecha || undefined,
    desde: filtros.desde || undefined,
    hasta: filtros.hasta || undefined,
    estado: filtros.estado || undefined,
  };
}

function hayFiltros(filtros: FiltrosAsistencia): boolean {
  return Object.values(filtros).some((valor) => valor !== undefined && valor !== "");
}

function SelectorHorarioEstudiante({
  estudianteId,
  value,
  onChange,
}: {
  estudianteId: string;
  value: string;
  onChange: (id: string, nombre?: string) => void;
}) {
  const [pagina, setPagina] = useState(1);
  const [total, setTotal] = useState(0);
  const [seleccionada, setSeleccionada] = useState<{ id: string; nombre: string } | null>(null);
  const cargar = useCallback(
    async (signal: AbortSignal) => {
      const resultado = await listarAsignacionesDeEstudiante(
        estudianteId,
        {},
        { page: pagina, pageSize: 20 },
        signal,
      );
      if (!signal.aborted) setTotal(resultado.totalItems);
      return resultado;
    },
    [estudianteId, pagina],
  );
  const asignaciones = useApiQuery(cargar);
  const opcionesPagina =
    asignaciones.status === "success"
      ? asignaciones.data.items.map((item) => ({
          id: item.horarioId,
          nombre: `${item.programaNombre || "Programa no disponible"} · ${item.periodoAcademico} · ${item.vigente ? "Vigente" : "Cerrado"}`,
        }))
      : [];
  const opciones = [...new Map(opcionesPagina.map((item) => [item.id, item])).values()];
  if (seleccionada && seleccionada.id === value && !opciones.some((item) => item.id === value)) {
    opciones.unshift(seleccionada);
  }
  return (
    <div className="field">
      <label>
        Horario
        <select
          value={value}
          disabled={asignaciones.status === "loading"}
          onChange={(event) => {
            const id = event.target.value;
            const opcion = opciones.find((item) => item.id === id) ?? null;
            setSeleccionada(opcion);
            onChange(id, opcion?.nombre);
          }}
        >
          <option value="">Todos mis horarios</option>
          {opciones.map((item) => (
            <option key={item.id} value={item.id}>
              {item.nombre}
            </option>
          ))}
        </select>
      </label>
      {asignaciones.status === "loading" && <small>Cargando tus horarios…</small>}
      {asignaciones.status === "error" && (
        <ErrorMessage error={asignaciones.error} onRetry={asignaciones.reload} />
      )}
      {total > 20 && (
        <Pagination
          label="Paginación de horarios para asistencia"
          page={pagina}
          pageSize={20}
          totalItems={total}
          onPageChange={setPagina}
        />
      )}
    </div>
  );
}

function AsistenciaConsultaBase({ perfil }: { perfil: PerfilConsulta }) {
  const headingId = useId();
  const sesion = useSesionActual();
  const rolSesion = sesion.status === "success" ? sesion.data.rol : null;
  const [formulario, setFormulario] = useState(FILTROS_VACIOS);
  const [consulta, setConsulta] = useState<FiltrosAsistencia | null>(
    perfil === "estudiante" ? {} : null,
  );
  const [page, setPage] = useState(1);
  const [errorFormulario, setErrorFormulario] = useState("");
  const [nombresHorarios, setNombresHorarios] = useState<Record<string, string>>({});

  const load = useCallback(
    async (signal: AbortSignal): Promise<ResultadoConsulta> => {
      if (sesion.status !== "success" || rolSesion !== perfil || !consulta) {
        return {
          tipo: "historial",
          pagina: { items: [], page: 1, pageSize: PAGE_SIZE, totalItems: 0 },
        };
      }

      if (
        perfil === "jefeDepartamento" &&
        consulta.horarioId &&
        consulta.bloqueId &&
        consulta.fecha
      ) {
        const imparticion = {
          horarioId: consulta.horarioId,
          bloqueId: consulta.bloqueId,
          fecha: consulta.fecha,
        };
        if (consulta.estudianteId) {
          const registro = await obtenerAsistenciaImparticion(
            imparticion,
            consulta.estudianteId,
            signal,
          );
          return { tipo: "estudiante", registro };
        }
        if (!consulta.estado) {
          const pagina = await listarAsistenciaImparticion(
            imparticion,
            { page, pageSize: PAGE_SIZE },
            signal,
          );
          return { tipo: "imparticion", pagina };
        }
      }

      const pagina = await listarAsistencias(consulta, { page, pageSize: PAGE_SIZE }, signal);
      return { tipo: "historial", pagina };
    },
    [consulta, page, sesion.status, rolSesion, perfil],
  );
  const resultados = useApiQuery(load);

  function consultar(event: FormEvent) {
    event.preventDefault();
    const filtros = convertirFiltros(formulario);
    if (filtros.fecha && (filtros.desde || filtros.hasta)) {
      setErrorFormulario("La fecha exacta no se puede combinar con un rango de fechas.");
      return;
    }
    if (filtros.desde && filtros.hasta && filtros.desde > filtros.hasta) {
      setErrorFormulario("La fecha inicial no puede ser posterior a la fecha final.");
      return;
    }
    if (perfil === "jefeDepartamento" && !hayFiltros(filtros)) {
      setErrorFormulario("Indica al menos un criterio para realizar la consulta.");
      return;
    }
    setErrorFormulario("");
    setPage(1);
    setConsulta(filtros);
  }

  if (sesion.status === "loading") return <LoadingIndicator label="Comprobando permisos…" />;
  if (sesion.status === "error") return <ErrorMessage error={sesion.error} />;
  if (sesion.data.rol !== perfil) return <ErrorMessage error={new ApiError(403)} />;

  const esEstudiante = perfil === "estudiante";

  return (
    <section className="module asistencia-page estudiante-redesign" aria-labelledby={headingId}>
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <ClipboardCheck size={24} />
        </span>
        <div>
          <h1 id={headingId}>{esEstudiante ? "Mi asistencia" : "Consulta de asistencia"}</h1>
          <p>
            {esEstudiante
              ? "Consulta tus registros de asistencia por horario, bloque y fecha."
              : "Consulta la asistencia de los estudiantes por impartición o historial."}
          </p>
        </div>
      </header>

      <form className="card asistencia-filtros module-form" onSubmit={consultar}>
        {!esEstudiante && (
          <label>
            Estudiante (identificador)
            <input
              aria-label="Identificador del estudiante"
              value={formulario.estudianteId}
              onChange={(event) =>
                setFormulario((actual) => ({ ...actual, estudianteId: event.target.value }))
              }
              placeholder="UUID del estudiante"
            />
          </label>
        )}
        {esEstudiante && sesion.data.personaId ? (
          <SelectorHorarioEstudiante
            estudianteId={sesion.data.personaId}
            value={formulario.horarioId}
            onChange={(horarioId, nombre) => {
              setFormulario((actual) => ({ ...actual, horarioId }));
              if (nombre) setNombresHorarios((actuales) => ({ ...actuales, [horarioId]: nombre }));
            }}
          />
        ) : !esEstudiante ? (
          <label>
            Horario (identificador)
            <input
              aria-label="Identificador del horario"
              value={formulario.horarioId}
              onChange={(event) =>
                setFormulario((actual) => ({ ...actual, horarioId: event.target.value }))
              }
              placeholder="UUID del horario"
            />
          </label>
        ) : (
          <p role="status">Tu cuenta no tiene un perfil de estudiante asociado.</p>
        )}
        {esEstudiante ? (
          <details>
            <summary>Filtro avanzado por bloque</summary>
            <label>
              Identificador del bloque
              <input
                aria-label="Identificador del bloque"
                value={formulario.bloqueId}
                onChange={(event) =>
                  setFormulario((actual) => ({ ...actual, bloqueId: event.target.value }))
                }
                placeholder="UUID del bloque"
              />
            </label>
          </details>
        ) : (
          <label>
            Bloque (identificador)
            <input
              aria-label="Identificador del bloque"
              value={formulario.bloqueId}
              onChange={(event) =>
                setFormulario((actual) => ({ ...actual, bloqueId: event.target.value }))
              }
              placeholder="UUID del bloque"
            />
          </label>
        )}
        <label>
          Fecha exacta
          <input
            aria-label="Fecha exacta"
            type="date"
            value={formulario.fecha}
            onChange={(event) =>
              setFormulario((actual) => ({ ...actual, fecha: event.target.value }))
            }
          />
        </label>
        <label>
          Desde
          <input
            aria-label="Fecha desde"
            type="date"
            value={formulario.desde}
            onChange={(event) =>
              setFormulario((actual) => ({ ...actual, desde: event.target.value }))
            }
          />
        </label>
        <label>
          Hasta
          <input
            aria-label="Fecha hasta"
            type="date"
            value={formulario.hasta}
            onChange={(event) =>
              setFormulario((actual) => ({ ...actual, hasta: event.target.value }))
            }
          />
        </label>
        <label>
          Estado
          <select
            aria-label="Estado de asistencia"
            value={formulario.estado}
            onChange={(event) =>
              setFormulario((actual) => ({
                ...actual,
                estado: event.target.value as EstadoAsistencia | "",
              }))
            }
          >
            <option value="">Todos los estados</option>
            {ESTADOS_ASISTENCIA.map((estado) => (
              <option key={estado} value={estado}>
                {ETIQUETAS_ESTADO[estado]}
              </option>
            ))}
          </select>
        </label>
        <div className="asistencia-filtros__acciones">
          <button type="submit" className="btn btn-primary">
            <Search size={17} aria-hidden="true" />
            Consultar
          </button>
          <button
            type="button"
            className="btn"
            onClick={() => {
              setFormulario(FILTROS_VACIOS);
              setErrorFormulario("");
              setPage(1);
              setConsulta(esEstudiante ? {} : null);
            }}
          >
            Limpiar filtros
          </button>
        </div>
      </form>

      {errorFormulario && (
        <p className="field-error" role="alert">
          {errorFormulario}
        </p>
      )}

      {consulta ? (
        <>
          <p className="estudiante-applied" role="status">
            {hayFiltros(consulta)
              ? `Filtros aplicados: ${Object.entries(consulta)
                  .filter(([, valor]) => valor)
                  .map(
                    ([clave, valor]) =>
                      `${({ estudianteId: "Estudiante", horarioId: "Horario", bloqueId: "Bloque", fecha: "Fecha", desde: "Desde", hasta: "Hasta", estado: "Estado" } as Record<string, string>)[clave]}: ${clave === "estado" ? ETIQUETAS_ESTADO[valor as EstadoAsistencia] : clave === "horarioId" && typeof valor === "string" ? (nombresHorarios[valor] ?? valor) : valor}`,
                  )
                  .join(" · ")}`
              : "Mostrando todos tus registros."}
          </p>
          <QueryContent
            query={resultados}
            onRetry={resultados.reload}
            loadingLabel="Consultando registros de asistencia…"
            emptyMessage="No hay registros que coincidan con los criterios indicados."
            isEmpty={(resultado) =>
              resultado.tipo !== "estudiante" && resultado.pagina.items.length === 0
            }
          >
            {(resultado) => (
              <div className="card">
                {resultado.tipo === "estudiante" ? (
                  <table className="table">
                    <thead>
                      <tr>
                        <th scope="col">Estudiante</th>
                        <th scope="col">Fecha</th>
                        <th scope="col">Horario</th>
                        <th scope="col">Bloque</th>
                        <th scope="col">Estado</th>
                      </tr>
                    </thead>
                    <tbody>
                      <tr>
                        <td>
                          <code>{resultado.registro.estudianteId}</code>
                        </td>
                        <td>{resultado.registro.fecha}</td>
                        <td>
                          <code>{resultado.registro.horarioId}</code>
                        </td>
                        <td>
                          <code>{resultado.registro.bloqueId}</code>
                        </td>
                        <td>
                          <EstadoAsistenciaBadge estado={resultado.registro.estado} />
                        </td>
                      </tr>
                    </tbody>
                  </table>
                ) : resultado.tipo === "imparticion" ? (
                  <table className="table">
                    <thead>
                      <tr>
                        <th scope="col">Estudiante</th>
                        <th scope="col">Estado</th>
                      </tr>
                    </thead>
                    <tbody>
                      {resultado.pagina.items.map((item) => (
                        <tr key={item.estudianteId}>
                          <td>
                            <strong>{item.nombreEstudiante}</strong>
                            <small className="asistencia-id">{item.estudianteId}</small>
                          </td>
                          <td>
                            <EstadoAsistenciaBadge estado={item.estado} />
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                ) : (
                  <table className="table">
                    <thead>
                      <tr>
                        {!esEstudiante && <th scope="col">Estudiante</th>}
                        <th scope="col">Fecha</th>
                        <th scope="col">Horario</th>
                        <th scope="col">Bloque</th>
                        <th scope="col">Estado</th>
                      </tr>
                    </thead>
                    <tbody>
                      {resultado.pagina.items.map((item) => (
                        <tr
                          key={`${item.horarioId}-${item.bloqueId}-${item.fecha}-${item.estudianteId}`}
                        >
                          {!esEstudiante && (
                            <td>
                              <code>{item.estudianteId}</code>
                            </td>
                          )}
                          <td>{item.fecha}</td>
                          <td>
                            <code>{item.horarioId}</code>
                          </td>
                          <td>
                            <code>{item.bloqueId}</code>
                          </td>
                          <td>
                            <EstadoAsistenciaBadge estado={item.estado} />
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
                {resultado.tipo !== "estudiante" && (
                  <Pagination
                    label="Paginación de asistencia"
                    page={resultado.pagina.page}
                    pageSize={resultado.pagina.pageSize}
                    totalItems={resultado.pagina.totalItems}
                    onPageChange={setPage}
                  />
                )}
              </div>
            )}
          </QueryContent>
        </>
      ) : (
        <p className="feedback feedback--empty" role="status">
          Completa uno o varios filtros para consultar los registros de asistencia.
        </p>
      )}

      {esEstudiante && (
        <p className="asistencia-ayuda">
          Solo se muestran registros existentes de tu cuenta. Una ausencia de registro no se
          interpreta como una ausencia confirmada.
        </p>
      )}
    </section>
  );
}

export function MiAsistenciaPage() {
  return <AsistenciaConsultaBase perfil="estudiante" />;
}

export function ConsultaAsistenciaPage() {
  return <AsistenciaConsultaBase perfil="jefeDepartamento" />;
}
