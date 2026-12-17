import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { ExportacionesPanel } from "./ExportacionesPanel";
import { useSesionActual } from "../useSesionActual";
import { FileDown } from "lucide-react";
import "./ReportesPage.css";

/** Listados y datos personales autorizados para cualquier perfil autenticado. */
export function ExportacionesPage() {
  const sesion = useSesionActual();
  if (sesion.status === "loading") return <LoadingIndicator label="Comprobando permisos…" />;
  if (sesion.status === "error")
    return <ErrorMessage error={sesion.error} onRetry={sesion.reload} />;
  return (
    <section className="module reportes-page">
      <header className="page-header reportes-header">
        <span className="reportes-header-icon">
          <FileDown size={24} aria-hidden="true" />
        </span>
        <div>
          <p className="reportes-eyebrow">DOCUMENTOS ACADÉMICOS</p>
          <h1>Exportaciones</h1>
          <p>Descarga información personal y listados autorizados para tu perfil.</p>
        </div>
      </header>
      <ExportacionesPanel rol={sesion.data.rol} />
    </section>
  );
}
