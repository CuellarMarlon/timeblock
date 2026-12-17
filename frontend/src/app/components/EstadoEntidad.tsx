import { LoaderCircle, Power, PowerOff } from "lucide-react";
import { useApiMutation } from "../../api/useApiMutation";
import { ErrorMessage } from "./ErrorMessage";

interface EstadoEntidadProps {
  id: string;
  nombre: string;
  activo: boolean;
  cambiar: (id: string, activo: boolean) => Promise<unknown>;
  onSaved: () => void;
  mostrarEstado?: boolean;
  accionEnTabla?: boolean;
}

export function EstadoEntidad({
  id,
  nombre,
  activo,
  cambiar,
  onSaved,
  mostrarEstado = true,
  accionEnTabla = false,
}: EstadoEntidadProps) {
  const estado = useApiMutation(cambiar);
  async function alternar() {
    const resultado = await estado.run(id, !activo);
    if (resultado.ok) onSaved();
  }
  return (
    <>
      {mostrarEstado && (
        <span className={`badge ${activo ? "badge--libre" : ""}`}>
          {activo ? "Activo" : "Inactivo"}
        </span>
      )}{" "}
      <button
        type="button"
        className={accionEnTabla ? "btn-icon table-action" : "btn"}
        aria-label={`${activo ? "Inactivar" : "Reactivar"} ${nombre}`}
        title={accionEnTabla ? `${activo ? "Inactivar" : "Reactivar"} ${nombre}` : undefined}
        aria-busy={accionEnTabla && estado.state.status === "loading" ? true : undefined}
        disabled={estado.state.status === "loading"}
        onClick={alternar}
      >
        {accionEnTabla ? (
          estado.state.status === "loading" ? (
            <LoaderCircle aria-hidden="true" />
          ) : activo ? (
            <PowerOff aria-hidden="true" />
          ) : (
            <Power aria-hidden="true" />
          )
        ) : estado.state.status === "loading" ? (
          "Guardando…"
        ) : activo ? (
          "Inactivar"
        ) : (
          "Reactivar"
        )}
      </button>
      {estado.state.status === "error" && <ErrorMessage error={estado.state.error} />}
    </>
  );
}
