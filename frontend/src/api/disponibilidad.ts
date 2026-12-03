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
