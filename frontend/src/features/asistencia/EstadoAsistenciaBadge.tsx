import {
  ETIQUETAS_ESTADO,
  estadoVisual,
  type EstadoAsistencia,
} from "./estadoAsistencia";

interface EstadoAsistenciaBadgeProps {
  estado: EstadoAsistencia | null | undefined;
}

export function EstadoAsistenciaBadge({ estado }: EstadoAsistenciaBadgeProps) {
  const visual = estadoVisual(estado);
  return <span className={`badge badge--${visual}`}>{ETIQUETAS_ESTADO[visual]}</span>;
}
