import { obtenerSesion } from "../api/sesion";
import { useApiQuery } from "../api/useApiQuery";

/** La sesión controla la presentación; la API comprueba los permisos reales. */
export function useSesionActual() {
  return useApiQuery(obtenerSesion);
}
