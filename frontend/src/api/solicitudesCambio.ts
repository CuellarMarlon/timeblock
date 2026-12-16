import { apiClient } from "./client";
import type { PageParams, PagedResult } from "./types";

export const ESTADOS_SOLICITUD_CAMBIO = [
  "pendiente",
  "enRevision",
  "aprobada",
  "rechazada",
  "cancelada",
] as const;

export type EstadoSolicitudCambio = (typeof ESTADOS_SOLICITUD_CAMBIO)[number];

export interface CoordinadorApoyoResponse {
  id: string;
  nombre: string;
  especialidad: string;
}

export interface ApoyoSolicitudResponse {
  id: string;
  nombre: string | null;
}

export interface SolicitudCambioResponse {
  id: string;
  estudianteId: string;
  nombreEstudiante: string;
  horarioOriginalId: string;
  programaId: string;
  periodoAcademico: string;
  fechaSolicitud: string;
  estado: EstadoSolicitudCambio;
  motivo: string;
  coordinadorApoyo: ApoyoSolicitudResponse | null;
  fechaResolucion: string | null;
  resultado: string | null;
  horarioNuevoId: string | null;
  coordinadorResolutorId: string | null;
}

export interface FiltrosSolicitudesCambio extends PageParams {
  estado?: EstadoSolicitudCambio;
  horarioOriginalId?: string;
}

export interface CrearSolicitudCambioRequest {
  horarioOriginalId: string;
  motivo: string;
  coordinadorApoyoId?: string;
}

export interface CambiarApoyoRequest {
  coordinadorApoyoId: string;
}

export interface AprobarSolicitudRequest {
  horarioNuevoId: string;
  resultado?: string;
}

export interface RechazarSolicitudRequest {
  resultado: string;
}

export interface CancelarSolicitudRequest {
  motivo?: string;
}

const BASE_URL = "/api/solicitudes-cambio";

export function crearSolicitudCambio(
  request: CrearSolicitudCambioRequest,
): Promise<SolicitudCambioResponse> {
  return apiClient.post<SolicitudCambioResponse>(BASE_URL, request);
}

export function listarMisSolicitudes(
  filtros: FiltrosSolicitudesCambio = {},
  signal?: AbortSignal,
): Promise<PagedResult<SolicitudCambioResponse>> {
  return apiClient.get<PagedResult<SolicitudCambioResponse>>(BASE_URL, {
    query: { ...filtros },
    signal,
  });
}

export function listarBandejaSolicitudes(
  filtros: FiltrosSolicitudesCambio = {},
  signal?: AbortSignal,
): Promise<PagedResult<SolicitudCambioResponse>> {
  return apiClient.get<PagedResult<SolicitudCambioResponse>>(`${BASE_URL}/bandeja`, {
    query: { ...filtros },
    signal,
  });
}

export function obtenerSolicitudCambio(
  solicitudId: string,
  signal?: AbortSignal,
): Promise<SolicitudCambioResponse> {
  return apiClient.get<SolicitudCambioResponse>(`${BASE_URL}/${solicitudId}`, {
    signal,
  });
}

export function cambiarApoyoSolicitud(
  solicitudId: string,
  request: CambiarApoyoRequest,
): Promise<SolicitudCambioResponse> {
  return apiClient.put<SolicitudCambioResponse>(
    `${BASE_URL}/${solicitudId}/apoyo`,
    request,
  );
}

export function listarCoordinadoresApoyo(
  horarioId: string,
  signal?: AbortSignal,
): Promise<CoordinadorApoyoResponse[]> {
  return apiClient.get<CoordinadorApoyoResponse[]>(
    `/api/horarios/${horarioId}/coordinadores-apoyo`,
    { signal },
  );
}

export function ponerSolicitudEnRevision(
  solicitudId: string,
): Promise<SolicitudCambioResponse> {
  return apiClient.post<SolicitudCambioResponse>(
    `${BASE_URL}/${solicitudId}/revision`,
  );
}

export function aprobarSolicitudCambio(
  solicitudId: string,
  request: AprobarSolicitudRequest,
): Promise<SolicitudCambioResponse> {
  return apiClient.post<SolicitudCambioResponse>(
    `${BASE_URL}/${solicitudId}/aprobacion`,
    request,
  );
}

export function rechazarSolicitudCambio(
  solicitudId: string,
  request: RechazarSolicitudRequest,
): Promise<SolicitudCambioResponse> {
  return apiClient.post<SolicitudCambioResponse>(
    `${BASE_URL}/${solicitudId}/rechazo`,
    request,
  );
}

export function cancelarSolicitudCambio(
  solicitudId: string,
  request?: CancelarSolicitudRequest,
): Promise<SolicitudCambioResponse> {
  return apiClient.post<SolicitudCambioResponse>(
    `${BASE_URL}/${solicitudId}/cancelacion`,
    request,
  );
}
