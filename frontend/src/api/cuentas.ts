import { apiClient } from "./client";

/** Cuenta con su vínculo (CuentaResumen del contrato). */
export interface Cuenta {
  id: string;
  usuario: string;
  personaId: string | null;
  activa: boolean;
  esAdministradora: boolean;
}

/** Respuesta al crear una cuenta (CuentaCreada). */
export interface CuentaCreada {
  id: string;
  usuario: string;
  personaId: string;
  activa: boolean;
}

export interface DatosCuenta {
  personaId: string;
  usuario: string;
  contrasena: string;
}

/** Crea la cuenta de una persona existente y activa. */
export function crearCuenta(datos: DatosCuenta): Promise<CuentaCreada> {
  return apiClient.post<CuentaCreada>("/api/cuentas", datos);
}

/** Consulta una cuenta por su identificador. */
export function obtenerCuenta(id: string, signal?: AbortSignal): Promise<Cuenta> {
  return apiClient.get<Cuenta>(`/api/cuentas/${id}`, { signal });
}

/** Activa o desactiva una cuenta. Responde 204. */
export function cambiarEstadoCuenta(id: string, activa: boolean): Promise<void> {
  return apiClient.put<void>(`/api/cuentas/${id}/estado`, { activa });
}

/** Restablece la contraseña de una cuenta. Responde 204. */
export function restablecerContrasena(id: string, nueva: string): Promise<void> {
  return apiClient.put<void>(`/api/cuentas/${id}/contrasena`, { nueva });
}
