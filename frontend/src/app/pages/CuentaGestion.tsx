import { useCallback, useState, type FormEvent } from "react";
import { cambiarEstadoCuenta, obtenerCuenta, restablecerContrasena } from "../../api/cuentas";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { QueryContent } from "../components/QueryContent";
import { SuccessMessage } from "../components/SuccessMessage";
import "./ProgramasPage.css";
interface CuentaGestionProps {
  cuentaId: string;
  /** Se llama tras cambiar el estado, para refrescar el listado. */
  onCambio?: () => void;
}

/** Consulta una cuenta y permite activarla, desactivarla y restablecer su contraseña. */
export function CuentaGestion({ cuentaId, onCambio }: CuentaGestionProps) {
  const load = useCallback((signal: AbortSignal) => obtenerCuenta(cuentaId, signal), [cuentaId]);
  const cuenta = useApiQuery(load);

  const cambiarEstado = useApiMutation(
    useCallback((activa: boolean) => cambiarEstadoCuenta(cuentaId, activa), [cuentaId]),
  );
  const restablecer = useApiMutation(
    useCallback((nueva: string) => restablecerContrasena(cuentaId, nueva), [cuentaId]),
  );

  const [confirmando, setConfirmando] = useState<boolean | null>(null);
  const [nueva, setNueva] = useState("");
  const [errorNueva, setErrorNueva] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  async function aplicarEstado(activa: boolean) {
    setAviso(null);
    const resultado = await cambiarEstado.run(activa);
    setConfirmando(null);
    if (resultado.ok) {
      setAviso(
        activa ? "Cuenta activada." : "Cuenta desactivada. Sus sesiones abiertas dejan de valer.",
      );
      cuenta.reload();
      onCambio?.();
    }
  }

  async function enviarContrasena(event: FormEvent) {
    event.preventDefault();
    setAviso(null);
    if (!nueva) {
      setErrorNueva("La nueva contraseña es obligatoria.");
      return;
    }
    setErrorNueva(null);

    const resultado = await restablecer.run(nueva);
    // La contraseña no se conserva en pantalla tras enviar.
    setNueva("");
    if (resultado.ok) setAviso("Contraseña restablecida. Se cerraron las sesiones anteriores.");
  }

  return (
    <section className="module-panel" aria-labelledby="cuenta-gestion-titulo">
      <h2 id="cuenta-gestion-titulo">Gestionar cuenta</h2>

      <QueryContent
        query={cuenta}
        onRetry={cuenta.reload}
        loadingLabel="Cargando cuenta…"
        isEmpty={() => false}
      >
        {(datos) => (
          <div className="card form-card">
            <dl>
              <dt>Usuario</dt>
              <dd>{datos.usuario}</dd>
              <dt>Persona vinculada</dt>
              <dd>{datos.personaId ?? "Ninguna (cuenta administrativa)"}</dd>
              <dt>Estado</dt>
              <dd>{datos.activa ? "Activa" : "Desactivada"}</dd>
            </dl>

            {aviso && <SuccessMessage message={aviso} />}

            {confirmando === null ? (
              <button type="button" className="btn" onClick={() => setConfirmando(!datos.activa)}>
                {datos.activa ? "Desactivar cuenta" : "Activar cuenta"}
              </button>
            ) : (
              <div className="notice" role="alertdialog" aria-label="Confirmar cambio de estado">
                <p>
                  {confirmando
                    ? "¿Activar esta cuenta?"
                    : "¿Desactivar esta cuenta? No podrá iniciar sesión ni usar sesiones abiertas."}
                </p>
                <div className="form-actions">
                  <button type="button" className="btn" onClick={() => setConfirmando(null)}>
                    Cancelar
                  </button>
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={cambiarEstado.state.status === "loading"}
                    onClick={() => aplicarEstado(confirmando)}
                  >
                    Confirmar
                  </button>
                </div>
              </div>
            )}
            {cambiarEstado.state.status === "error" && (
              <ErrorMessage error={cambiarEstado.state.error} />
            )}

            <form className="module-form" onSubmit={enviarContrasena} noValidate>
              <label>
                Nueva contraseña
                <input
                  type="password"
                  value={nueva}
                  autoComplete="new-password"
                  onChange={(e) => setNueva(e.target.value)}
                  aria-invalid={errorNueva ? true : undefined}
                />
              </label>
              {errorNueva && <p className="field-error">{errorNueva}</p>}
              {restablecer.state.status === "error" && (
                <ErrorMessage error={restablecer.state.error} />
              )}
              <div className="form-actions">
                <button
                  type="submit"
                  className="btn btn-primary"
                  disabled={restablecer.state.status === "loading"}
                >
                  {restablecer.state.status === "loading" ? "Guardando…" : "Restablecer contraseña"}
                </button>
              </div>
            </form>
          </div>
        )}
      </QueryContent>
    </section>
  );
}
