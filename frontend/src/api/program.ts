import { apiClient } from "./client";
import type { PagedResult, PageParams } from "./types";

/** Programa académico (ProgramaResponse del contrato). */
export interface Programa {
  id: string;
  nombre: string;
  planEstudio: string;
  activo?: boolean;
}

/** Asignatura (AsignaturaResponse del contrato). */
export interface Asignatura {
  id: string;
  nombre: string;
  activo?: boolean;
}

export function cambiarEstadoPrograma(id: string, activo: boolean) {
  return apiClient.put<Programa>(`/api/programas/${id}/estado`, { activo });
}

export function cambiarEstadoAsignatura(id: string, activo: boolean) {
  return apiClient.put<Asignatura>(`/api/asignaturas/${id}/estado`, { activo });
}

/** Datos para crear o actualizar un programa. */
export interface ProgramaInput {
  nombre: string;
  planEstudio: string;
}

/** Datos para crear o actualizar una asignatura. */
export interface AsignaturaInput {
  nombre: string;
}

/** Filtros opcionales del listado de programas. */
export interface ProgramaFiltros {
  /** Parte del nombre, sin distinguir mayúsculas. */
  nombre?: string;
}

/** Lista programas con paginación y filtros opcionales. */
export function listarProgramas(params: PageParams & ProgramaFiltros, signal?: AbortSignal) {
  return apiClient.get<PagedResult<Programa>>("/api/programas", { query: { ...params }, signal });
}

/** Consulta un programa por id. */
export function obtenerPrograma(id: string, signal?: AbortSignal) {
  return apiClient.get<Programa>(`/api/programas/${id}`, { signal });
}

/** Crea un programa. */
export function crearPrograma(input: ProgramaInput) {
  return apiClient.post<Programa>("/api/programas", input);
}

/** Actualiza un programa. */
export function actualizarPrograma(id: string, input: ProgramaInput) {
  return apiClient.put<Programa>(`/api/programas/${id}`, input);
}

/** Elimina un programa sin dependencias. */
export function eliminarPrograma(id: string) {
  return apiClient.delete<void>(`/api/programas/${id}`);
}

/** Lista asignaturas con paginación. */
export function listarAsignaturas(params: PageParams & { nombre?: string }, signal?: AbortSignal) {
  return apiClient.get<PagedResult<Asignatura>>("/api/asignaturas", {
    query: { ...params },
    signal,
  });
}

/** Crea una asignatura. */
export function crearAsignatura(input: AsignaturaInput) {
  return apiClient.post<Asignatura>("/api/asignaturas", input);
}

/** Actualiza una asignatura. */
export function actualizarAsignatura(id: string, input: AsignaturaInput) {
  return apiClient.put<Asignatura>(`/api/asignaturas/${id}`, input);
}

/** Elimina una asignatura sin dependencias. */
export function eliminarAsignatura(id: string) {
  return apiClient.delete<void>(`/api/asignaturas/${id}`);
}

/** Lista las asignaturas asociadas a un programa. */
export function listarAsignaturasDePrograma(
  programaId: string,
  params: PageParams,
  signal?: AbortSignal,
) {
  return apiClient.get<PagedResult<Asignatura>>(`/api/programas/${programaId}/asignaturas`, {
    query: { ...params },
    signal,
  });
}

/** Asocia una asignatura a un programa. */
export function asociarAsignatura(programaId: string, asignaturaId: string) {
  return apiClient.put<void>(`/api/programas/${programaId}/asignaturas/${asignaturaId}`);
}

/** Desvincula una asignatura de un programa. */
export function desasociarAsignatura(programaId: string, asignaturaId: string) {
  return apiClient.delete<void>(`/api/programas/${programaId}/asignaturas/${asignaturaId}`);
}
