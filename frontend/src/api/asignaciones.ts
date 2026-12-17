import { apiClient } from "./client";
import type { PageParams, PagedResult } from "./types";

export interface Asignacion {
  estudianteId: string;
  horarioId: string;
  programaId: string;
  programaNombre?: string | null;
  periodoAcademico: string;
  fechaAsignacion: string;
  fechaFinAsignacion: string | null;
  vigente: boolean;
}

export interface MiHorario {
  id: string;
  programaNombre: string;
  periodoAcademico: string;
  clases: {
    bloque: string;
    asignatura: string;
    fecha: string;
    horaInicio: string | null;
    horaFin: string | null;
    aulaId: string | null;
    edificio: string | null;
  }[];
}

export function obtenerMiHorario(horarioId: string, signal?: AbortSignal): Promise<MiHorario> {
  return apiClient.get<MiHorario>(`/api/mis-horarios/${horarioId}`, { signal });
}

export type AsignacionEstudiante = Asignacion;

export interface ResultadoAsignacion {
  estudianteId: string;
  asignado: boolean;
  fechaAsignacion: string | null;
  motivo: string | null;
}

export interface ResumenAsignacion {
  asignados: number;
  rechazados: number;
  resultados: ResultadoAsignacion[];
}

export interface FiltrosAsignaciones {
  vigentes?: boolean;
}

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

export function listarAsignacionesEstudiante(
  estudianteId: string,
  vigentes: boolean,
  paginacion: PageParams = { page: 1, pageSize: 100 },
  signal?: AbortSignal,
): Promise<PagedResult<AsignacionEstudiante>> {
  return listarAsignacionesDeEstudiante(estudianteId, { vigentes }, paginacion, signal);
}
