import { apiClient } from "./client";
import type { PageParams, PagedResult } from "./types";

export type EstadoAula = "libre" | "ocupada";

/** Clase que ocupa un aula en la franja consultada. No incluye datos de personas. */
export interface Ocupacion {
  horarioId: string;
  programaId: string;
  programaNombre: string;
  periodo: string;
  fecha: string;
  horaInicio: string;
  horaFin: string;
}

/** Estado de un aula en la franja consultada. */
export interface AulaDisponibilidad {
  aulaId: string;
  edificio: string;
  capacidad: number;
  ocupada: boolean;
  ocupaciones: Ocupacion[];
}

/** Filtros de la consulta: fecha y franja son obligatorios. */
export interface FiltrosDisponibilidad {
  fecha: string;
  horaInicio: string;
  horaFin: string;
  edificio?: string;
  estado?: EstadoAula;
}

export interface HorarioDisponible {
  horarioId: string;
  programaId: string;
  programaNombre: string;
  periodo: string;
  estado: string;
  clases: { aulaId: string; fecha: string; horaInicio: string; horaFin: string }[];
}

export function consultarDisponibilidadHorarios(
  filtros: Pick<FiltrosDisponibilidad, "fecha" | "horaInicio" | "horaFin">,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<HorarioDisponible>> {
  return apiClient.get<PagedResult<HorarioDisponible>>("/api/disponibilidad/horarios", {
    query: { ...filtros, ...paginacion },
    signal,
  });
}

/**
 Consulta la disponibilidad de las aulas en una fecha y franja.
 */
export function consultarDisponibilidadAulas(
  filtros: FiltrosDisponibilidad,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<AulaDisponibilidad>> {
  return apiClient.get<PagedResult<AulaDisponibilidad>>("/api/disponibilidad/aulas", {
    query: { ...filtros, ...paginacion },
    signal,
  });
}
