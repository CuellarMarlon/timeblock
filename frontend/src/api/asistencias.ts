import { apiClient } from "./client";
import type { PageParams, PagedResult } from "./types";
import type {
  AsistenciaDeEstudiante,
  EstadoAsistencia,
  RegistroAsistencia,
} from "../features/asistencia/estadoAsistencia";

export type Asistencia = RegistroAsistencia;
export type AsistenciaEstudiante = AsistenciaDeEstudiante;

export interface FiltrosAsistencia {
  estudianteId?: string;
  horarioId?: string;
  bloqueId?: string;
  fecha?: string;
  desde?: string;
  hasta?: string;
  estado?: EstadoAsistencia;
}

export interface ImparticionAsistencia {
  horarioId: string;
  bloqueId: string;
  fecha: string;
}

export type AsistenciaConsulta = Omit<RegistroAsistencia, "estado"> & {
  estado: EstadoAsistencia | null;
};

export function listarAsistenciaImparticion(
  imparticion: ImparticionAsistencia,
  paginacion: PageParams = { page: 1, pageSize: 100 },
  signal?: AbortSignal,
): Promise<PagedResult<AsistenciaEstudiante>> {
  const { horarioId, bloqueId, fecha } = imparticion;
  return apiClient.get<PagedResult<AsistenciaEstudiante>>(
    `/api/horarios/${horarioId}/imparticiones/${bloqueId}/${fecha}/asistencias`,
    { query: { ...paginacion }, signal },
  );
}

export function obtenerAsistenciaImparticion(
  imparticion: ImparticionAsistencia,
  estudianteId: string,
  signal?: AbortSignal,
): Promise<AsistenciaConsulta> {
  const { horarioId, bloqueId, fecha } = imparticion;
  return apiClient.get<AsistenciaConsulta>(
    `/api/horarios/${horarioId}/imparticiones/${bloqueId}/${fecha}/asistencias/${estudianteId}`,
    { signal },
  );
}

export function registrarAsistencia(
  imparticion: ImparticionAsistencia,
  estudianteId: string,
  estado: EstadoAsistencia,
): Promise<Asistencia> {
  const { horarioId, bloqueId, fecha } = imparticion;
  return apiClient.put<Asistencia>(
    `/api/horarios/${horarioId}/imparticiones/${bloqueId}/${fecha}/asistencias/${estudianteId}`,
    { estado },
  );
}

export function listarAsistencias(
  filtros: FiltrosAsistencia,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<Asistencia>> {
  return apiClient.get<PagedResult<Asistencia>>("/api/asistencias", {
    query: { ...filtros, ...paginacion },
    signal,
  });
}
