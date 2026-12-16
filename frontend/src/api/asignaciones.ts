import { apiClient } from "./client";
import type { PageParams, PagedResult } from "./types";

export interface AsignacionEstudiante {
  estudianteId: string;
  horarioId: string;
  programaId: string;
  periodoAcademico: string;
  fechaAsignacion: string;
  fechaFinAsignacion: string | null;
  vigente: boolean;
}

export function listarAsignacionesEstudiante(
  estudianteId: string,
  vigentes: boolean,
  paginacion: PageParams = { page: 1, pageSize: 100 },
  signal?: AbortSignal,
): Promise<PagedResult<AsignacionEstudiante>> {
  return apiClient.get<PagedResult<AsignacionEstudiante>>(
    `/api/estudiantes/${estudianteId}/asignaciones`,
    { query: { vigentes, ...paginacion }, signal },
  );
}
