import { apiClient } from "./client";
import type { Persona, PersonaInput } from "./persons";
import type { PageParams, PagedResult } from "./types";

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

/** Filtro opcional del listado de cuentas. */
export interface FiltrosCuentas {
  personaId?: string;
}

/** Datos para crear una persona y su cuenta en un único envío. */
export interface DatosPersonaConCuenta {
  persona: PersonaInput;
  usuario: string;
  contrasena: string;
}

/** Respuesta del alta conjunta: la persona creada y su cuenta. */
export interface PersonaConCuenta {
  persona: Persona & { activo: boolean };
  cuenta: CuentaCreada;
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

/** Lista cuentas con paginación, incluida la administrativa (personaId nulo). */
export function listarCuentas(
  filtros: FiltrosCuentas,
  paginacion: PageParams,
  signal?: AbortSignal,
): Promise<PagedResult<Cuenta>> {
  return apiClient.get<PagedResult<Cuenta>>("/api/cuentas", {
    query: { ...filtros, ...paginacion },
    signal,
  });
}

/** Crea persona, perfil y cuenta de forma atómica. */
export function crearPersonaConCuenta(datos: DatosPersonaConCuenta): Promise<PersonaConCuenta> {
  return apiClient.post<PersonaConCuenta>("/api/cuentas/persona", datos);
}
