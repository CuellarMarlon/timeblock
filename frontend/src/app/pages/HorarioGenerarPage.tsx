import { useId } from "react";
import { Link } from "react-router-dom";
import { ArrowLeft, CalendarPlus } from "lucide-react";
import { cargarCatalogos } from "../../api/catalogos";
import { useApiQuery } from "../../api/useApiQuery";
import { QueryContent } from "../components/QueryContent";
import { GeneracionForm } from "./GeneracionForm";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

export function HorarioGenerarPage() {
  const headingId = useId();
  const catalogos = useApiQuery(cargarCatalogos);

  return (
    <section className="module coord-page" aria-labelledby={headingId}>
      <header className="page-header">
        <div className="coord-header-content">
          <span className="coord-header-icon">
            <CalendarPlus aria-hidden="true" />
          </span>
          <div>
            <span className="coord-eyebrow">Planificación académica</span>
            <h1 id={headingId}>Generar horario</h1>
            <p>
              Elige el programa, las fechas, las franjas semanales, los bloques candidatos con su
              orden y los criterios. La selección de bloques no se guarda: hay que repetirla al
              regenerar.
            </p>
          </div>
        </div>
        <Link className="btn" to="/horarios">
          <ArrowLeft size={17} aria-hidden="true" /> Volver a los horarios
        </Link>
      </header>

      <QueryContent
        query={catalogos}
        onRetry={catalogos.reload}
        loadingLabel="Cargando datos del formulario…"
        isEmpty={() => false}
      >
        {(datos) => <GeneracionForm catalogos={datos} />}
      </QueryContent>
    </section>
  );
}
