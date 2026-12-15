import { useState, type SyntheticEvent } from "react";
import { useNavigate } from "react-router-dom";
import { cambiarContrasena } from "../../api/sesion";
import { useApiMutation } from "../../api/useApiMutation";
import { ErrorMessage } from "../components/ErrorMessage";
import "./ProgramasPage.css";

type Errores = Partial<Record<"actual" | "nueva" | "confirmacion", string>>;

/** Formulario opcional para cambiar la contraseña de la sesión actual. */
export function CambiarContrasenaForm() {
  const navigate = useNavigate();
  const cambiar = useApiMutation(cambiarContrasena);

  const [actual, setActual] = useState("");
  const [nueva, setNueva] = useState("");
  const [confirmacion, setConfirmacion] = useState("");
  const [errores, setErrores] = useState<Errores>({});

  async function enviar(event: SyntheticEvent) {
    event.preventDefault();

    const nuevos: Errores = {};
    if (!actual) nuevos.actual = "La contraseña actual es obligatoria.";
    if (!nueva) nuevos.nueva = "La nueva contraseña es obligatoria.";
    if (nueva && confirmacion !== nueva) nuevos.confirmacion = "Las contraseñas no coinciden.";
    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0) return;

    const resultado = await cambiar.run({ actual, nueva });
    // Las contraseñas no se conservan en pantalla tras enviar.
    setActual("");
    setNueva("");
    setConfirmacion("");
    if (resultado.ok) {
      navigate("/login", {
        replace: true,
        state: { aviso: "Contraseña cambiada. Inicia sesión con la nueva." },
      });
    }
  }

  return (
    <form
      className="module-form card form-card"
      aria-label="Cambiar contraseña"
      onSubmit={enviar}
      noValidate
    >
      <h2>Cambiar contraseña</h2>
      <p>Es opcional. Al cambiarla se cerrará tu sesión y tendrás que entrar con la nueva.</p>

      <label>
        Contraseña actual
        <input
          type="password"
          value={actual}
          autoComplete="current-password"
          onChange={(e) => setActual(e.target.value)}
          aria-invalid={errores.actual ? true : undefined}
        />
      </label>
      {errores.actual && <p className="field-error">{errores.actual}</p>}

      <label>
        Nueva contraseña
        <input
          type="password"
          value={nueva}
          autoComplete="new-password"
          onChange={(e) => setNueva(e.target.value)}
          aria-invalid={errores.nueva ? true : undefined}
        />
      </label>
      {errores.nueva && <p className="field-error">{errores.nueva}</p>}

      <label>
        Repite la nueva contraseña
        <input
          type="password"
          value={confirmacion}
          autoComplete="new-password"
          onChange={(e) => setConfirmacion(e.target.value)}
          aria-invalid={errores.confirmacion ? true : undefined}
        />
      </label>
      {errores.confirmacion && <p className="field-error">{errores.confirmacion}</p>}

      {cambiar.state.status === "error" && <ErrorMessage error={cambiar.state.error} />}

      <div className="form-actions">
        <button
          type="submit"
          className="btn btn-primary"
          disabled={cambiar.state.status === "loading"}
        >
          {cambiar.state.status === "loading" ? "Guardando…" : "Cambiar contraseña"}
        </button>
      </div>
    </form>
  );
}
