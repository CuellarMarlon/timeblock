export const ESTADOS_ASISTENCIA = [
  'presente',
  'ausente',
  'tardanza',
  'justificada',
] as const;

export type EstadoAsistencia = (typeof ESTADOS_ASISTENCIA)[number];

export type EstadoVisual = EstadoAsistencia | 'sinRegistro';

export interface RegistroAsistencia {
  horarioId: string;
  bloqueId: string;
  fecha: string;
  estudianteId: string;
  estado: EstadoAsistencia;
}

export interface AsistenciaDeEstudiante {
  estudianteId: string;
  nombreEstudiante: string;
  estado: EstadoAsistencia | null;
}

export const ETIQUETAS_ESTADO: Record<EstadoVisual, string> = {
  sinRegistro: 'Sin registrar',
  presente: 'Presente',
  ausente: 'Ausente',
  tardanza: 'Tardanza',
  justificada: 'Justificada',
};

export function esEstadoAsistencia(valor: unknown): valor is EstadoAsistencia {
  return (
    typeof valor === 'string' &&
    (ESTADOS_ASISTENCIA as readonly string[]).includes(valor)
  );
}

export function estadoVisual(
  estado: EstadoAsistencia | null | undefined,
): EstadoVisual {
  return estado ?? 'sinRegistro';
}

export function esAusenciaConfirmada(
  estado: EstadoAsistencia | null | undefined,
): boolean {
  return estado === 'ausente';
}
