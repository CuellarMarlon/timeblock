import { apiClient } from "./client";
import type { PageParams, PagedResult, QueryParams } from "./types";

export const TIPOS_REPORTE = [
  "horarios-generados",
  "bloques-mas-impartidos",
  "horarios-validados",
  "comparacion-programas",
] as const;

export type TipoReporte = (typeof TIPOS_REPORTE)[number];
export type DireccionOrden = "asc" | "desc";
export type TipoGrafico = "barras" | "barrasHorizontales" | "lineas";

export interface OrdenReporte {
  ordenarPor?: string;
  direccion?: DireccionOrden;
}

/** Filtros compartidos; cada reporte utiliza solo los que admite su contrato. */
export interface FiltrosReporte {
  programaId?: string;
  programaIds?: string[];
  desde?: string;
  hasta?: string;
  estado?: string;
  complejidad?: string;
  tipoActividad?: string;
  limite?: number;
  [filtro: string]: string | number | boolean | string[] | null | undefined;
}

export interface ConsultaReporte extends FiltrosReporte, PageParams, OrdenReporte {}

export interface GraficoPunto {
  clave: string;
  etiqueta: string;
  valor: number | null;
}

export interface SerieGrafico {
  nombre: string;
  puntos: GraficoPunto[];
}

export interface GraficoReporte {
  id: string;
  titulo: string;
  tipo: TipoGrafico;
  ejeX: string;
  ejeY: string;
  series: SerieGrafico[];
}

export interface GraficosReporte {
  graficos: GraficoReporte[];
}

export type FilaReporte = Record<string, unknown>;

/** Consulta una página del reporte con filtros y ordenación en el servidor. */
export async function listarReporte<T = FilaReporte>(
  reporte: TipoReporte,
  consulta: ConsultaReporte = {},
  signal?: AbortSignal,
): Promise<PagedResult<T>> {
  const datos = await apiClient.get<PagedResult<T> | T[]>(`/api/reportes/${reporte}`, {
    query: consulta,
    signal,
  });
  if (reporte === "bloques-mas-impartidos" || reporte === "comparacion-programas") {
    if (!Array.isArray(datos)) throw new Error("El reporte debía devolver una lista.");
    return { items: datos, page: 1, pageSize: Math.max(1, datos.length), totalItems: datos.length };
  }
  if (Array.isArray(datos)) throw new Error("El reporte debía devolver una página.");
  return datos;
}

/** Obtiene los gráficos calculados sobre todo el conjunto filtrado. */
export function obtenerGraficosReporte(
  reporte: TipoReporte,
  filtros: FiltrosReporte = {},
  signal?: AbortSignal,
): Promise<GraficosReporte> {
  return apiClient.get<GraficosReporte>(`/api/reportes/${reporte}/graficos`, {
    query: filtros,
    signal,
  });
}

/** Parámetros de consulta convertidos a un objeto apto para el cliente HTTP. */
export function crearConsultaReporte(
  filtros: FiltrosReporte,
  paginacion: PageParams,
  orden: OrdenReporte,
): QueryParams {
  return { ...filtros, ...paginacion, ...orden };
}
