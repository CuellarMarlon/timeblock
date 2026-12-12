import { apiClient } from "./client";
import type { NivelComplejidad, TipoActividad } from "./bloques";
import type { PageParams, PagedResult } from "./types";

// La API manda el estado en camelCase.
export type EstadoHorario =
  | "generado"
  | "pendienteValidacion"
  | "validado"
  | "enRevision"
  | "aprobado"
  | "requiereRegeneracion"
  | "rechazado"
  | "cancelado";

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
