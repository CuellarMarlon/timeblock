import { apiClient } from "./client";
import type { PageParams, PagedResult } from "./types";

/** Asignación de un horario a un estudiante, con su vigencia en UTC. */
export interface Asignacion {
  estudianteId: string;
  horarioId: string;
  programaId: string;
  periodoAcademico: string;
  fechaAsignacion: string;
  fechaFinAsignacion: string | null;
  vigente: boolean;
}

/** Resultado de asignar a un estudiante concreto. */
export interface ResultadoAsignacion {
  estudianteId: string;
  asignado: boolean;
  fechaAsignacion: string | null;
  motivo: string | null;
}

/** Resultado de una asignación individual o múltiple. */
export interface ResumenAsignacion {
  asignados: number;
  rechazados: number;
  resultados: ResultadoAsignacion[];
}

export interface FiltrosAsignaciones {
  vigentes?: boolean;
}

/** Asigna un horario aprobado a uno o varios estudiantes matriculados. */
export function asignarHorario(
  horarioId: string,
  coordinadorId: string,
  estudiantesIds: string[],
): Promise<ResumenAsignacion> {
  return apiClient.post<ResumenAsignacion>(`/api/horarios/${horarioId}/asignaciones`, {
    coordinadorId,
    estudiantesIds,
  });
}

/** Cierra la asignación abierta de un estudiante; las fechas las fija el servidor. */
export function cerrarAsignacion(horarioId: string, estudianteId: string): Promise<Asignacion> {
  return apiClient.post<Asignacion>(
    `/api/horarios/${horarioId}/asignaciones/${estudianteId}/cierre`,
  );
}

export function listarAsignacionesDeHorario(
  horarioId: string,
  filtros: FiltrosAsignaciones,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<Asignacion>> {
  return apiClient.get<PagedResult<Asignacion>>(`/api/horarios/${horarioId}/asignaciones`, {
    query: { ...filtros, ...paginacion },
    signal,
  });
}

export function listarAsignacionesDeEstudiante(
  estudianteId: string,
  filtros: FiltrosAsignaciones,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<Asignacion>> {
  return apiClient.get<PagedResult<Asignacion>>(`/api/estudiantes/${estudianteId}/asignaciones`, {
    query: { ...filtros, ...paginacion },
    signal,
  });
}
