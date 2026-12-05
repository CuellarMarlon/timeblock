import { apiClient } from "./client";

export type Rol = "administrador" | "estudiante" | "coordinador" | "jefeDepartamento";

export interface Sesion {
  cuentaId: string;
  usuario: string;
  rol: Rol;
  personaId: string | null;
  nombre: string | null;
}

/** Datos para iniciar sesión. */
export interface Credenciales {
  usuario: string;
  contrasena: string;
}

/** Datos para cambiar la contraseña de la sesión actual. */
export interface CambioContrasena {
  actual: string;
  nueva: string;
}

export function obtenerSesion(signal?: AbortSignal): Promise<Sesion> {
  return apiClient.get<Sesion>("/api/sesion", { signal });
}

/** Inicia sesión: la API pone la cookie y devuelve los datos de la sesión. */
export function iniciarSesion(credenciales: Credenciales): Promise<Sesion> {
  return apiClient.post<Sesion>("/api/sesion", credenciales);
}

/** Cierra la sesión actual. Responde 204, también si no había sesión. */
export function cerrarSesion(): Promise<void> {
  return apiClient.delete<void>("/api/sesion");
}

/** Cambia la contraseña. La API cierra la sesión actual al hacerlo. */
export function cambiarContrasena(datos: CambioContrasena): Promise<void> {
  return apiClient.put<void>("/api/sesion/contrasena", datos);
}
