import { useCallback, useId, useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { ArrowLeft, CalendarDays } from "lucide-react";
import { etiquetaNivelComplejidad, etiquetaTipoActividad } from "../../api/bloques";
import { listarAulas } from "../../api/aulas";
import {
  CATALOGOS_VACIOS,
  MAX_PAGE_SIZE,
  cargarCatalogos,
  nombreDe,
  type Catalogos,
} from "../../api/catalogos";
import { etiquetaEstadoHorario, obtenerHorario, type Horario } from "../../api/horarios";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { HorarioSemanal } from "../components/HorarioSemanal";
import { QueryContent } from "../components/QueryContent";
import { ResumenHorario } from "../components/ResumenHorario";
import { SuccessMessage } from "../components/SuccessMessage";
import { formatearFechaHora } from "../format";
import { tieneProgramacion } from "../semanas";
import { useSesionActual } from "../useSesionActual";
import { AccionesHorario } from "../components/AccionesHorario";
import { AsignacionesHorario } from "../components/AsignacionesHorario";
import { ValidacionRegistrada } from "../components/ValidacionRegistrada";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

// Muestra un horario con sus bloques y la fecha de cada uno
export function HorarioDetallePage() {
  const headingId = useId();
  const { horarioId = "" } = useParams();
  const location = useLocation();
  const sesion = useSesionActual();
  // Aviso que manda el formulario después de crear el horario
  const aviso = (location.state as { aviso?: string } | null)?.aviso;

  const catalogosQuery = useApiQuery(cargarCatalogos);
  const catalogos = catalogosQuery.status === "success" ? catalogosQuery.data : CATALOGOS_VACIOS;

  const load = useCallback((signal: AbortSignal) => obtenerHorario(horarioId, signal), [horarioId]);
  const horario = useApiQuery(load);
  const [avisoAccion, setAvisoAccion] = useState<string | null>(null);
  return (
    <section className="module coord-page" aria-labelledby={headingId}>
      <header className="page-header">
        <div className="coord-header-content">
          <span className="coord-header-icon">
            <CalendarDays aria-hidden="true" />
          </span>
          <div>
            <span className="coord-eyebrow">Planificación académica</span>
            <h1 id={headingId}>Detalle del horario</h1>
            <p>Datos del horario y bloques con la fecha en que se imparte cada uno.</p>
          </div>
        </div>
        <Link className="btn" to="/horarios">
          <ArrowLeft size={17} aria-hidden="true" /> Volver a los horarios
        </Link>
      </header>

      {aviso && <SuccessMessage message={aviso} />}
      {avisoAccion && <SuccessMessage message={avisoAccion} />}
      {catalogosQuery.status === "error" && (
        <ErrorMessage error={catalogosQuery.error} onRetry={catalogosQuery.reload} />
      )}

      <QueryContent
        query={horario}
        onRetry={horario.reload}
        loadingLabel="Cargando horario…"
        isEmpty={() => false}
      >
        {(datos) => (
          <>
            {datos.estado === "generado" &&
              sesion.status === "success" &&
              sesion.data.rol === "coordinador" &&
              sesion.data.personaId === datos.coordinadorId && (
                <div className="header-actions">
                  <Link className="btn" to={`/horarios/${datos.id}/corregir`}>
                    Corregir horario
                  </Link>
                  <Link className="btn" to={`/horarios/${datos.id}/regenerar`}>
                    Regenerar horario
                  </Link>
                </div>
              )}
            {sesion.status === "success" && (
              <AccionesHorario
                horario={datos}
                sesion={sesion.data}
                onHecho={(mensaje) => {
                  setAvisoAccion(mensaje);
                  horario.reload();
                }}
              />
            )}
            <dl className="card detail-list">
              <dt>Programa</dt>
              <dd>{nombreDe(catalogos.programas, datos.programaId)}</dd>
              <dt>Periodo académico</dt>
              <dd>{datos.periodoAcademico}</dd>
              <dt>Coordinador</dt>
              <dd>{nombreDe(catalogos.coordinadores, datos.coordinadorId)}</dd>
              <dt>Fecha de creación</dt>
              <dd>{formatearFechaHora(datos.fechaCreacion)}</dd>
              <dt>Estado</dt>
              <dd>
                <span className={`badge badge--horario-${datos.estado}`}>
                  {etiquetaEstadoHorario(datos.estado)}
                </span>
              </dd>
              <dt>Imparticiones</dt>
              <dd>{datos.cantTotalBloques}</dd>
            </dl>

            {datos.resumen && (
              <ResumenHorario
                resumen={datos.resumen}
                parametros={datos.parametros}
                catalogos={catalogos}
              />
            )}
            {["enRevision", "aprobado", "requiereRegeneracion", "rechazado"].includes(
              datos.estado,
            ) &&
              sesion.status === "success" &&
              (sesion.data.rol === "coordinador" || sesion.data.rol === "jefeDepartamento") && (
                <ValidacionRegistrada horarioId={datos.id} catalogos={catalogos} />
              )}
            {datos.estado === "aprobado" &&
              sesion.status === "success" &&
              sesion.data.rol === "coordinador" && (
                <AsignacionesHorario horario={datos} sesion={sesion.data} />
              )}

            {tieneProgramacion(datos.bloques) ? (
              <VistaSemanal horario={datos} catalogos={catalogos} />
            ) : (
              <section className="module-panel" aria-labelledby="horario-bloques-titulo">
                <h2 id="horario-bloques-titulo">Bloques y fechas</h2>

                {datos.bloques.length === 0 ? (
                  <p role="status">Este horario no tiene bloques asociados.</p>
                ) : (
                  <div className="card">
                    <table className="table">
                      <thead>
                        <tr>
                          <th scope="col">Fecha</th>
                          <th scope="col">Bloque</th>
                          <th scope="col">Asignatura</th>
                          <th scope="col">Actividad</th>
                          <th scope="col">Complejidad</th>
                        </tr>
                      </thead>
                      <tbody>
                        {datos.bloques.map((bloque) => (
                          <tr key={`${bloque.bloqueId}-${bloque.fecha}`}>
                            <td>{bloque.fecha}</td>
                            <td>
                              <Link to={`/bloques/${bloque.bloqueId}`}>{bloque.descripcion}</Link>
                              {bloque.bloqueActivo === false && " (inactivo)"}
                            </td>
                            <td>{nombreDe(catalogos.asignaturas, bloque.asignaturaId)}</td>
                            <td>{etiquetaTipoActividad(bloque.tipoActividad)}</td>
                            <td>{etiquetaNivelComplejidad(bloque.nivelComplejidad)}</td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </section>
            )}
          </>
        )}
      </QueryContent>
    </section>
  );
}

function VistaSemanal({ horario, catalogos }: { horario: Horario; catalogos: Catalogos }) {
  const cargarAulas = useCallback(
    (signal: AbortSignal) => listarAulas({}, { page: 1, pageSize: MAX_PAGE_SIZE }, signal),
    [],
  );
  const aulas = useApiQuery(cargarAulas);

  return (
    <>
      {aulas.status === "error" && <ErrorMessage error={aulas.error} onRetry={aulas.reload} />}
      <HorarioSemanal
        imparticiones={horario.bloques}
        catalogos={catalogos}
        aulas={aulas.status === "success" ? aulas.data.items : []}
        periodo={horario.periodoAcademico}
      />
    </>
  );
}
