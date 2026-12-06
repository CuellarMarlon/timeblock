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

export interface ResumenAsistencia {
  total: number;
  sinRegistro: number;
  porEstado: Record<EstadoAsistencia, number>;
  otros: number;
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

export function resumirAsistencia(
  items: ReadonlyArray<{ estado: string | null | undefined }>,
): ResumenAsistencia {
  const resumen: ResumenAsistencia = {
    total: items.length,
    sinRegistro: 0,
    porEstado: { presente: 0, ausente: 0, tardanza: 0, justificada: 0 },
    otros: 0,
  };

  for (const item of items) {
    if (item.estado === null || item.estado === undefined) {
      resumen.sinRegistro += 1;
    } else if (esEstadoAsistencia(item.estado)) {
      resumen.porEstado[item.estado] += 1;
    } else {
      resumen.otros += 1;
    }
  }

  return resumen;
}
