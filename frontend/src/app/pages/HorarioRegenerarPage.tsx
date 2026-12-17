import { useCallback, useId } from "react";
import { Link, useParams } from "react-router-dom";
import { cargarCatalogos } from "../../api/catalogos";
import { obtenerHorario } from "../../api/horarios";
import { useApiQuery } from "../../api/useApiQuery";
import { QueryContent } from "../components/QueryContent";
import { ResumenHorario } from "../components/ResumenHorario";
import { GeneracionForm } from "./GeneracionForm";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

export function HorarioRegenerarPage() {
  const headingId = useId();
  const { horarioId = "" } = useParams();

  const catalogos = useApiQuery(cargarCatalogos);
  const cargar = useCallback(
    (signal: AbortSignal) => obtenerHorario(horarioId, signal),
    [horarioId],
  );
  const horario = useApiQuery(cargar);

  return (
    <section className="module coord-page" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Regenerar horario</h1>
          <p>
            Cambia los criterios y vuelve a generar la programación de este mismo horario. Si no hay
            solución, se conserva la programación actual.
          </p>
        </div>
        <Link className="btn" to={`/horarios/${horarioId}`}>
          ← Volver al horario
        </Link>
      </header>

      <p className="notice" role="status">
        Vuelve a indicar las fechas y a seleccionar y ordenar los bloques candidatos: no se
        conservan al generar.
      </p>

      <QueryContent
        query={catalogos}
        onRetry={catalogos.reload}
        loadingLabel="Cargando datos del formulario…"
        isEmpty={() => false}
      >
        {(datosCatalogos) => (
          <QueryContent
            query={horario}
            onRetry={horario.reload}
            loadingLabel="Cargando horario…"
            isEmpty={() => false}
          >
            {(datos) => (
              <>
                {datos.resumen && (
                  <details className="coord-filter-panel">
                    <summary>Consultar resumen del horario actual</summary>
                    <ResumenHorario
                      resumen={datos.resumen}
                      parametros={datos.parametros}
                      catalogos={datosCatalogos}
                    />
                  </details>
                )}
                <GeneracionForm key={datos.id} catalogos={datosCatalogos} horario={datos} />
              </>
            )}
          </QueryContent>
        )}
      </QueryContent>
    </section>
  );
}
