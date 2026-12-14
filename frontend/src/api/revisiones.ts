import { apiClient } from "./client";
import type { EstadoHorario, Horario } from "./horarios";
import type { PageParams, PagedResult } from "./types";
import type { DatosGeneracion } from "./generacion";
export type DecisionRevision = "aprobado" | "solicitarNuevaGeneracion";

/** Revisión del jefe de departamento sobre un horario. */
export interface Revision {
  id: string;
  horarioId: string;
  programaId: string;
  jefeDepartamentoId: string;
  fechaRevision: string;
  decision: DecisionRevision;
  observaciones: string | null;
  criteriosNuevaGeneracion: string | null;
  estadoHorario: EstadoHorario;
  horarioSustitutoId: string | null;
}

/**
 * Datos de una revisión. Los criterios son obligatorios con
 * `solicitarNuevaGeneracion` y no se admiten con `aprobado`.
 */
export interface DatosRevision {
  decision: DecisionRevision;
  observaciones?: string;
  criteriosNuevaGeneracion?: string;
}

export interface FiltrosRevisiones {
  horarioId?: string;
  programaId?: string;
  decision?: DecisionRevision;
  pendienteRegeneracion?: boolean;
}

export const OBSERVACIONES_MAX = 2000;
export const CRITERIOS_MAX = 4000;

/** Registra la revisión; el jefe lo determina la sesión. */
export function revisarHorario(horarioId: string, datos: DatosRevision): Promise<Revision> {
  return apiClient.post<Revision>(`/api/horarios/${horarioId}/revision`, datos);
}

export function listarRevisiones(
  filtros: FiltrosRevisiones,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<Revision>> {
  return apiClient.get<PagedResult<Revision>>("/api/revisiones", {
    query: { ...filtros, ...paginacion },
    signal,
  });
}

export function obtenerRevision(id: string, signal?: AbortSignal): Promise<Revision> {
  return apiClient.get<Revision>(`/api/revisiones/${id}`, { signal });
}

/**
 * Genera el horario sustituto de una revisión que solicitó nueva generación.
 * El cuerpo es el de la generación sin `programaId`; el original pasa a
 * `rechazado` si el sustituto se genera. Responde 201 con el horario nuevo.
 */
export function regenerarDesdeRevision(
  revisionId: string,
  datos: DatosGeneracion,
): Promise<Horario> {
  return apiClient.post<Horario>(`/api/revisiones/${revisionId}/regenerar`, datos);
}
