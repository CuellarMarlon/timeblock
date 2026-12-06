import { ApiError } from "../api/errors";
import { obtenerSesion } from "../api/sesion";
import { useApiQuery } from "../api/useApiQuery";

export interface PermisosAdministrador {
  cargando: boolean;
  sinSesion: boolean;
  esAdministrador: boolean;
}

/** Indica si la sesión actual es de administrador */
export function usePermisosAdministrador(): PermisosAdministrador {
  const sesion = useApiQuery(obtenerSesion);

  if (sesion.status === "loading") {
    return { cargando: true, sinSesion: false, esAdministrador: false };
  }
  if (sesion.status === "success") {
    return {
      cargando: false,
      sinSesion: false,
      esAdministrador: sesion.data.rol === "administrador",
    };
  }

  const estado = sesion.error instanceof ApiError ? sesion.error.status : 0;
  return { cargando: false, sinSesion: estado === 401, esAdministrador: false };
}
