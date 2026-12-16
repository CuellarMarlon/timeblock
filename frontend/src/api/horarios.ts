import { apiClient } from "./client";
import type { NivelComplejidad, TipoActividad } from "./bloques";
import type { PageParams, PagedResult } from "./types";

// La API manda el estado en camelCase.
export const ESTADOS_HORARIO = [
  "generado",
  "pendienteValidacion",
  "validado",
  "enRevision",
  "aprobado",
  "requiereRegeneracion",
  "rechazado",
  "cancelado",
] as const;

export type EstadoHorario = (typeof ESTADOS_HORARIO)[number];

export function etiquetaEstadoHorario(estado: EstadoHorario): string {
  return estado.replace(/([a-z])([A-Z])/g, "$1_$2").toUpperCase();
}

// Un bloque dentro de un horario, con la fecha en que se imparte (YYYY-MM-DD)
export interface BloqueEnHorario {
  bloqueId: string;
  descripcion: string;
  asignaturaId: string;
  tipoActividad: TipoActividad;
  nivelComplejidad: NivelComplejidad;
  fecha: string;
  // Nulos solo en horarios anteriores a M6; los generados los traen completos
  horaInicio: string | null;
  horaFin: string | null;
  periodoImp: string | null;
  aulaId: string | null;
  bloqueActivo?: boolean;
}

export interface Proporciones {
  teoria: number;
  practica: number;
  laboratorio: number;
}

export interface ParametrosHorario {
  cantidadImparticiones: number;
  proporciones: Proporciones;
  coberturaMinima: number;
  nivelComplejidad: NivelComplejidad;
}

export interface CoberturaAsignatura {
  asignaturaId: string;
  bloquesSeleccionados: number;
  bloquesRequeridos: number;
  bloquesUtilizados: number;
}

export interface ResumenHorario {
  imparticiones: number;
  bloquesDistintos: number;
  porTipo: Proporciones;
  complejidadPromedio: number;
  nivelComplejidad: NivelComplejidad;
  cobertura: CoberturaAsignatura[] | null;
}

export interface Horario {
  id: string;
  programaId: string;
  periodoAcademico: string;
  coordinadorId: string;
  fechaInicioAutorizacion: string;
  fechaCreacion: string;
  estado: EstadoHorario;
  cantTotalBloques: number;
  parametros?: ParametrosHorario | null;
  resumen?: ResumenHorario | null;
  bloques: BloqueEnHorario[];
  // Revisión que pidió generar este horario como sustituto de otro; nula en los demás
  revisionOrigenId?: string | null;
}

export interface FiltrosHorarios {
  programaId?: string;
  periodoAcademico?: string;
  estado?: EstadoHorario;
}

export function listarHorarios(
  filtros: FiltrosHorarios,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<Horario>> {
  return apiClient.get<PagedResult<Horario>>("/api/horarios", {
    query: { ...filtros, ...paginacion },
    signal,
  });
}

export function obtenerHorario(id: string, signal?: AbortSignal): Promise<Horario> {
  return apiClient.get<Horario>(`/api/horarios/${id}`, { signal });
}

/** Validación registrada de un horario. */
export interface Validacion {
  id: string;
  horarioId: string;
  programaId: string;
  coordinadorId: string;
  fechaInicioAutorizacion: string;
  fechaValidacion: string;
  observaciones: string | null;
}

/** Envía a validación un horario generado y completo. Responde 204. */
export function enviarAValidacion(id: string): Promise<void> {
  return apiClient.post<void>(`/api/horarios/${id}/enviar-validacion`);
}

/** Devuelve a `generado` un horario pendiente, sin registrar validación. Responde 204. */
export function devolverACorreccion(id: string): Promise<void> {
  return apiClient.post<void>(`/api/horarios/${id}/devolver-correccion`);
}

/** Cancela un horario generado o pendiente. Responde 204. */
export function cancelarHorario(id: string): Promise<void> {
  return apiClient.post<void>(`/api/horarios/${id}/cancelar`);
}

/** Valida un horario pendiente; lo pasa a revisión. Las observaciones pueden ser nulas. */
export function validarHorario(id: string, observaciones: string | null): Promise<Validacion> {
  return apiClient.post<Validacion>(`/api/horarios/${id}/validar`, { observaciones });
}

/** Consulta la validación registrada; 404 si no existe. */
export function obtenerValidacion(id: string, signal?: AbortSignal): Promise<Validacion> {
  return apiClient.get<Validacion>(`/api/horarios/${id}/validacion`, { signal });
}
