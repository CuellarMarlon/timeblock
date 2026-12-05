import type { ReactNode } from "react";
import { ApiError } from "../../api/errors";
import { usePermisosAdministrador } from "../permisosAdministrador";
import { ErrorMessage } from "./ErrorMessage";
import { LoadingIndicator } from "./LoadingIndicator";

interface RequiereAdministradorProps {
  children: ReactNode;
}

/** Muestra el contenido solo a administradores; si no, carga, 401 o 403. */
export function RequiereAdministrador({ children }: RequiereAdministradorProps) {
  const permisos = usePermisosAdministrador();

  if (permisos.cargando) return <LoadingIndicator label="Comprobando permisos…" />;
  if (permisos.sinSesion) return <ErrorMessage error={new ApiError(401)} />;
  if (!permisos.esAdministrador) return <ErrorMessage error={new ApiError(403)} />;

  return <>{children}</>;
}
