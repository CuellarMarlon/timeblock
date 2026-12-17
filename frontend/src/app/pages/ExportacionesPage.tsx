import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { ExportacionesPanel } from "./ExportacionesPanel";
import { useSesionActual } from "../useSesionActual";

/** Listados y datos personales autorizados para cualquier perfil autenticado. */
export function ExportacionesPage() {
  const sesion = useSesionActual();
  if (sesion.status === "loading") return <LoadingIndicator label="Comprobando permisos…" />;
  if (sesion.status === "error")
    return <ErrorMessage error={sesion.error} onRetry={sesion.reload} />;
  return (
    <section className="module">
      <header className="page-header">
        <div>
          <h1>Exportaciones</h1>
          <p>Descarga información personal y listados autorizados para tu perfil.</p>
        </div>
      </header>
      <ExportacionesPanel rol={sesion.data.rol} />
    </section>
  );
}
