import { apiClient } from "./client";
import type { PageParams, PagedResult, QueryParams } from "./types";

export const TIPOS_REPORTE = [
  "horarios-generados",
  "bloques-mas-impartidos",
  "horarios-validados",
  "comparacion-programas",
  "asistencia-desempeno",
] as const;

export type TipoReporte = (typeof TIPOS_REPORTE)[number];
export type TipoReporteHorario = Exclude<TipoReporte, "asistencia-desempeno">;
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

export interface FiltroAsistenciaReporte {
  programaId: string;
  periodoAcademico?: string;
  horarioId?: string;
  desde?: string;
  hasta?: string;
}

export interface DesempenoComplejidad {
  nivel: string;
  imparticiones: number;
  estudiantesEvaluados: number;
  presentes: number;
  ausentes: number;
  tardanzas: number;
  justificadas: number;
  sinRegistro: number;
  tasaAsistencia: number | null;
  tasaInasistencia: number | null;
}

export interface ReporteAsistencia {
  desempenoHorarios: {
    programaId: string;
    programaNombre: string;
    horarioId: string;
    periodoAcademico: string;
    porComplejidad: DesempenoComplejidad[];
  }[];
  correlaciones: {
    programaId: string;
    programaNombre: string;
    periodoAcademico: string;
    imparticionesEvaluadas: number;
    estudiantesEvaluados: number;
    correlacionPearson: number | null;
    porComplejidad: DesempenoComplejidad[];
  }[];
  diezBloquesMayorInasistencia: {
    programaId: string;
    programaNombre: string;
    periodoAcademico: string;
    bloqueId: string;
    descripcion: string;
    nivelComplejidad: string;
    creadorId: string;
    creadorNombre: string;
    imparticiones: number;
    estudiantesEvaluados: number;
    presentes: number;
    ausentes: number;
    tardanzas: number;
    justificadas: number;
    sinRegistro: number;
    tasaInasistencia: number | null;
  }[];
  comparacionSolicitantes: {
    programaId: string;
    programaNombre: string;
    periodoAcademico: string;
    grupo: string;
    solicitantes: number;
    registrosSolicitantes: number;
    tasaSolicitantes: number | null;
    registrosGrupo: number;
    tasaGrupo: number | null;
    diferenciaPuntosPorcentuales: number | null;
  }[];
}

export function obtenerReporteAsistencia(
  filtros: FiltroAsistenciaReporte,
  signal?: AbortSignal,
): Promise<ReporteAsistencia> {
  return apiClient.get<ReporteAsistencia>("/api/reportes/asistencia-desempeno", {
    query: { ...filtros },
    signal,
  });
}

/** Consulta una página del reporte con filtros y ordenación en el servidor. */
export async function listarReporte<T = FilaReporte>(
  reporte: TipoReporteHorario,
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
  reporte: TipoReporteHorario,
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
