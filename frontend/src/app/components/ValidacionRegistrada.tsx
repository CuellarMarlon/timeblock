import { useCallback } from "react";
import { nombreDe, type Catalogos } from "../../api/catalogos";
import { ApiError } from "../../api/errors";
import { obtenerValidacion } from "../../api/horarios";
import { useApiQuery } from "../../api/useApiQuery";
import { formatearFechaHora } from "../format";
import { ErrorMessage } from "./ErrorMessage";
import { LoadingIndicator } from "./LoadingIndicator";

interface ValidacionRegistradaProps {
  horarioId: string;
  catalogos: Catalogos;
}

/** Validación registrada de un horario: quién la hizo, cuándo y con qué observaciones. */
export function ValidacionRegistrada({ horarioId, catalogos }: ValidacionRegistradaProps) {
  const cargar = useCallback(
    (signal: AbortSignal) => obtenerValidacion(horarioId, signal),
    [horarioId],
  );
  const validacion = useApiQuery(cargar);

  if (validacion.status === "loading") return <LoadingIndicator label="Cargando la validación…" />;
  if (validacion.status === "error") {
    // 404: el horario aún no se validó, no hay nada que mostrar.
    if (validacion.error instanceof ApiError && validacion.error.status === 404) return null;
    return <ErrorMessage error={validacion.error} onRetry={validacion.reload} />;
  }

  const datos = validacion.data;
  return (
    <section className="module-panel" aria-labelledby="validacion-titulo">
      <h2 id="validacion-titulo">Validación</h2>
      <dl className="card detail-list">
        <dt>Validado por</dt>
        <dd>{nombreDe(catalogos.coordinadores, datos.coordinadorId)}</dd>
        <dt>Fecha</dt>
        <dd>{formatearFechaHora(datos.fechaValidacion)}</dd>
        <dt>Autorización usada (inicio)</dt>
        <dd>{datos.fechaInicioAutorizacion}</dd>
        <dt>Observaciones</dt>
        <dd>{datos.observaciones ?? "Sin observaciones"}</dd>
      </dl>
    </section>
  );
}
