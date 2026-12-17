import { Navigate, NavLink, Outlet, useNavigate } from "react-router-dom";
import { useState } from "react";
import { ApiError } from "../../api/errors";
import { cerrarSesion } from "../../api/sesion";
import { useApiMutation } from "../../api/useApiMutation";
import { useSesionActual } from "../useSesionActual";
import "./AppLayout.css";

/**
 * Estructura visual común de Timeblock: barra lateral con la marca y la
 * navegación, y un área de contenido donde se muestra la página activa.
 * La navegación se adapta al perfil de la sesión validada por la API.
 * Sin sesión válida, lleva al inicio de sesión.
 */
export function AppLayout() {
  const navigate = useNavigate();
  const sesion = useSesionActual();
  const cerrar = useApiMutation(cerrarSesion);
  const [menuAbierto, setMenuAbierto] = useState(false);
  const rol = sesion.status === "success" ? sesion.data.rol : null;

  async function salir() {
    const resultado = await cerrar.run();
    if (resultado.ok) {
      navigate("/login", { replace: true, state: { aviso: "Has cerrado sesión." } });
    }
  }

  if (
    sesion.status === "error" &&
    sesion.error instanceof ApiError &&
    sesion.error.status === 401
  ) {
    return <Navigate to="/login" replace state={{ aviso: "Inicia sesión para continuar." }} />;
  }

  return (
    <div className="app-layout">
      <aside className="app-sidebar">
        <div className="app-sidebar-header">
          <div className="app-brand">
            <span className="app-logo" aria-hidden="true">
              T
            </span>
            <p className="app-name">Timeblock</p>
          </div>
          <button
            className="app-menu-toggle"
            type="button"
            aria-expanded={menuAbierto}
            aria-controls="app-menu"
            onClick={() => setMenuAbierto((abierto) => !abierto)}
          >
            {menuAbierto ? "Cerrar menú" : "Menú"}
          </button>
        </div>

        <div id="app-menu" className={`app-menu${menuAbierto ? " app-menu--abierto" : ""}`}>
          <nav
            aria-label="Navegación principal"
            onClick={(event) => {
              if ((event.target as HTMLElement).closest("a")) setMenuAbierto(false);
            }}
          >
            <ul className="app-nav">
              <li>
                <NavLink to="/" end>
                  Inicio
                </NavLink>
              </li>
              {rol === "administrador" && (
                <li>
                  <NavLink to="/personas">Personas y perfiles</NavLink>
                </li>
              )}
              {rol === "administrador" && (
                <li>
                  <NavLink to="/programas">Programas y asignaturas</NavLink>
                </li>
              )}
              {rol === "administrador" && (
                <li>
                  <NavLink to="/matricula">Matrícula</NavLink>
                </li>
              )}
              {rol === "administrador" && (
                <li>
                  <NavLink to="/cuentas">Cuentas</NavLink>
                </li>
              )}
              {rol === "coordinador" && (
                <li>
                  <NavLink to="/solicitudes-cambio/bandeja">Solicitudes de cambio</NavLink>
                </li>
              )}
              {rol === "coordinador" && (
                <li>
                  <NavLink to="/bloques">Bloques de contenido</NavLink>
                </li>
              )}
              {(rol === "coordinador" || rol === "jefeDepartamento") && (
                <li>
                  <NavLink to="/horarios">Horarios</NavLink>
                </li>
              )}
              {rol === "estudiante" && (
                <li>
                  <NavLink to="/mis-horarios">Mis horarios</NavLink>
                </li>
              )}
              {(rol === "coordinador" || rol === "jefeDepartamento") && (
                <li>
                  <NavLink to="/revisiones">Revisiones</NavLink>
                </li>
              )}
              {rol === "coordinador" && (
                <li>
                  <NavLink to="/asistencia/registro">Asistencia</NavLink>
                </li>
              )}
              {rol === "estudiante" && (
                <>
                  <li>
                    <NavLink to="/asistencia/mi">Mi asistencia</NavLink>
                  </li>
                  <li>
                    <NavLink to="/solicitudes-cambio">Mis solicitudes de cambio</NavLink>
                  </li>
                  <li>
                    <NavLink to="/solicitudes-cambio/nueva">Solicitar cambio de horario</NavLink>
                  </li>
                </>
              )}
              {rol === "jefeDepartamento" && (
                <li>
                  <NavLink to="/asistencia/consulta">Consulta de asistencia</NavLink>
                </li>
              )}
              {(rol === "coordinador" || rol === "jefeDepartamento") && (
                <li>
                  <NavLink to="/reportes">Reportes</NavLink>
                </li>
              )}
              {rol && (
                <li>
                  <NavLink to="/exportaciones">Exportaciones</NavLink>
                </li>
              )}
              {rol && (
                <li>
                  <NavLink to="/aulas">Aulas</NavLink>
                </li>
              )}
              {rol && (
                <li>
                  <NavLink to="/disponibilidad">Disponibilidad</NavLink>
                </li>
              )}
            </ul>
          </nav>

          {sesion.status === "success" && (
            <div className="app-session">
              <p className="app-user">{sesion.data.nombre ?? sesion.data.usuario}</p>
              <NavLink to="/cuenta" className="btn">
                Mi cuenta
              </NavLink>
              <button
                type="button"
                className="btn"
                onClick={salir}
                disabled={cerrar.state.status === "loading"}
              >
                Cerrar sesión
              </button>
              {cerrar.state.status === "error" && (
                <p className="field-error" role="alert">
                  No se pudo cerrar la sesión. Inténtalo de nuevo.
                </p>
              )}
            </div>
          )}

          <p className="app-description">Sistema para la gestión de horarios docentes.</p>
        </div>
      </aside>

      <main className="app-content">
        <Outlet />
      </main>
    </div>
  );
}
