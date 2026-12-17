import { useCallback, useId } from "react";
import { Link, useParams } from "react-router-dom";
import { cargarCatalogos, type Catalogos } from "../../api/catalogos";
import { ApiError } from "../../api/errors";
import { obtenerHorario } from "../../api/horarios";
import { obtenerRevision, type Revision } from "../../api/revisiones";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { QueryContent } from "../components/QueryContent";
import { ResumenHorario } from "../components/ResumenHorario";
import { useSesionActual } from "../useSesionActual";
import { GeneracionForm } from "./GeneracionForm";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

interface ContenidoProps {
  revision: Revision;
  catalogos: Catalogos;
  personaId: string | null;
}

function Contenido({ revision, catalogos, personaId }: ContenidoProps) {
  const cargarOriginal = useCallback(
    (signal: AbortSignal) => obtenerHorario(revision.horarioId, signal),
    [revision.horarioId],
  );
  const original = useApiQuery(cargarOriginal);

  return (
    <>
      <section className="card form-card" aria-label="Criterios del jefe de departamento">
        <h2>Criterios del jefe de departamento</h2>
        {revision.observaciones && (
          <>
            <h3>Observaciones</h3>
            <p>{revision.observaciones}</p>
          </>
        )}
        <h3>Criterios para la nueva generación</h3>
        <p>{revision.criteriosNuevaGeneracion}</p>
        <p className="notice">
          Interpreta estos criterios y fija los parámetros del nuevo horario. El sistema no los
          interpreta: el formulario parte de los parámetros del horario original.
        </p>
      </section>

      <QueryContent
        query={original}
        onRetry={original.reload}
        loadingLabel="Cargando el horario original…"
        isEmpty={() => false}
      >
        {(horario) => (
          <>
            <p>
              <Link to={`/horarios/${horario.id}`}>Consultar horario original</Link>
            </p>
            {horario.resumen && (
              <details className="coord-filter-panel">
                <summary>Consultar resumen del horario original</summary>
                <ResumenHorario
                  resumen={horario.resumen}
                  parametros={horario.parametros}
                  catalogos={catalogos}
                />
              </details>
            )}
            <GeneracionForm
              catalogos={catalogos}
              revision={revision}
              base={horario}
              coordinadorId={personaId ?? undefined}
            />
          </>
        )}
      </QueryContent>
    </>
  );
}

/** Genera el horario sustituto de una revisión que pidió una nueva generación. */
export function RegenerarSustitutoPage() {
  const headingId = useId();
  const { revisionId = "" } = useParams();
  const sesion = useSesionActual();

  const cargarRevision = useCallback(
    (signal: AbortSignal) => obtenerRevision(revisionId, signal),
    [revisionId],
  );
  const revision = useApiQuery(cargarRevision);
  const catalogos = useApiQuery(cargarCatalogos);

  return (
    <section className="module coord-page" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Generar horario sustituto</h1>
          <p>Genera el horario que reemplaza al rechazado por el jefe de departamento.</p>
        </div>
        <Link className="btn" to="/revisiones">
          ← Volver a las revisiones
        </Link>
      </header>

      {sesion.status === "loading" && <LoadingIndicator label="Comprobando permisos…" />}
      {sesion.status === "success" && sesion.data.rol !== "coordinador" && (
        <ErrorMessage error={new ApiError(403)} />
      )}

      {sesion.status === "success" && sesion.data.rol === "coordinador" && (
        <QueryContent
          query={revision}
          onRetry={revision.reload}
          loadingLabel="Cargando la revisión…"
          isEmpty={() => false}
        >
          {(datos) =>
            datos.decision !== "solicitarNuevaGeneracion" || datos.horarioSustitutoId ? (
              <p className="notice" role="status">
                {datos.horarioSustitutoId ? (
                  <>
                    Esta revisión ya originó su sustituto.{" "}
                    <Link to={`/horarios/${datos.horarioSustitutoId}`}>
                      Ver el horario sustituto
                    </Link>
                  </>
                ) : (
                  "Esta revisión no solicitó una nueva generación."
                )}
              </p>
            ) : (
              <QueryContent
                query={catalogos}
                onRetry={catalogos.reload}
                loadingLabel="Cargando datos…"
                isEmpty={() => false}
              >
                {(datosCatalogos) => (
                  <Contenido
                    revision={datos}
                    catalogos={datosCatalogos}
                    personaId={sesion.data.personaId}
                  />
                )}
              </QueryContent>
            )
          }
        </QueryContent>
      )}
    </section>
  );
}
