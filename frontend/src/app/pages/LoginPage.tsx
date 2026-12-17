import { useId, useState, type FormEvent } from "react";
import { ArrowRight, CalendarDays, LockKeyhole, UserRound } from "lucide-react";
import { Navigate, useLocation, useNavigate } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { iniciarSesion, obtenerSesion } from "../../api/sesion";
import { useApiMutation } from "../../api/useApiMutation";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { SuccessMessage } from "../components/SuccessMessage";
import "./LoginPage.css";

type Errores = Partial<Record<"usuario" | "contrasena", string>>;

/** Pantalla de inicio de sesión. Si ya hay una sesión válida, va al inicio. */
export function LoginPage() {
  const headingId = useId();
  const navigate = useNavigate();
  const aviso = (useLocation().state as { aviso?: string } | null)?.aviso;

  const sesionActual = useApiQuery(obtenerSesion);
  const iniciar = useApiMutation(iniciarSesion);

  const [usuario, setUsuario] = useState("");
  const [contrasena, setContrasena] = useState("");
  const [errores, setErrores] = useState<Errores>({});

  async function enviar(event: FormEvent) {
    event.preventDefault();

    const nuevos: Errores = {};
    if (!usuario.trim()) nuevos.usuario = "El usuario es obligatorio.";
    if (!contrasena) nuevos.contrasena = "La contraseña es obligatoria.";
    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0) return;

    const resultado = await iniciar.run({ usuario: usuario.trim(), contrasena });
    // La contraseña no se conserva en pantalla tras enviar.
    setContrasena("");
    if (resultado.ok) navigate("/", { replace: true });
  }

  if (sesionActual.status === "loading") {
    return (
      <main className="login">
        <LoadingIndicator label="Comprobando sesión…" />
      </main>
    );
  }
  if (sesionActual.status === "success") return <Navigate to="/" replace />;

  const error = iniciar.state.status === "error" ? iniciar.state.error : null;
  const credencialesInvalidas = error instanceof ApiError && error.status === 401;

  return (
    <main className="login">
      <div className="login__layout">
        <div className="login__intro">
          <div className="login__brand">
            <span className="login__brand-icon">
              <CalendarDays size={22} aria-hidden="true" />
            </span>
            <span>Timeblock</span>
          </div>
          <div className="login__intro-copy">
            <span className="login__eyebrow">ESPACIO ACADÉMICO</span>
            <h2>Un espacio para organizar tu tiempo.</h2>
            <p>Accede a Timeblock y mantén tu organización académica en un solo lugar.</p>
          </div>
          <div className="login__intro-footer">
            TIMEBLOCK <span aria-hidden="true">/</span> ORGANIZACIÓN ACADÉMICA
          </div>
        </div>
        <section className="login__card card" aria-labelledby={headingId}>
          <div className="login__card-heading">
            <span className="login__eyebrow">BIENVENIDO</span>
            <h1 id={headingId}>Iniciar sesión</h1>
            <p>Accede a Timeblock con tu usuario y contraseña.</p>
          </div>

          {aviso && <SuccessMessage message={aviso} />}

          <form className="module-form" onSubmit={enviar} noValidate>
            <label>
              Usuario
              <span className="login__input-wrap">
                <UserRound size={19} aria-hidden="true" />
                <input
                  value={usuario}
                  autoComplete="username"
                  onChange={(e) => setUsuario(e.target.value)}
                  aria-invalid={errores.usuario ? true : undefined}
                  aria-describedby={errores.usuario ? `${headingId}-usuario-error` : undefined}
                />
              </span>
            </label>
            {errores.usuario && (
              <p className="field-error" id={`${headingId}-usuario-error`}>
                {errores.usuario}
              </p>
            )}

            <label>
              Contraseña
              <span className="login__input-wrap">
                <LockKeyhole size={19} aria-hidden="true" />
                <input
                  type="password"
                  value={contrasena}
                  autoComplete="current-password"
                  onChange={(e) => setContrasena(e.target.value)}
                  aria-invalid={errores.contrasena ? true : undefined}
                  aria-describedby={
                    errores.contrasena ? `${headingId}-contrasena-error` : undefined
                  }
                />
              </span>
            </label>
            {errores.contrasena && (
              <p className="field-error" id={`${headingId}-contrasena-error`}>
                {errores.contrasena}
              </p>
            )}

            {credencialesInvalidas && (
              <p className="feedback feedback--error" role="alert">
                Usuario o contraseña incorrectos, o la cuenta no está activa.
              </p>
            )}
            {error !== null && !credencialesInvalidas && <ErrorMessage error={error} />}
            <div className="form-actions">
              <button
                type="submit"
                className="btn btn-primary"
                disabled={iniciar.state.status === "loading"}
              >
                {iniciar.state.status === "loading" ? "Entrando…" : "Entrar"}
                <ArrowRight size={18} aria-hidden="true" />
              </button>
            </div>
          </form>
        </section>
      </div>
    </main>
  );
}
