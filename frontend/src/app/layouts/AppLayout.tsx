import { Navigate, NavLink, Outlet, useNavigate } from "react-router-dom";
import { useState, type ReactNode } from "react";
import {
  BookOpen,
  Building2,
  CalendarDays,
  CalendarPlus,
  ClipboardCheck,
  FileDown,
  GraduationCap,
  House,
  Layers,
  ListChecks,
  LogOut,
  Menu,
  MessageSquareText,
  SlidersHorizontal,
  UserCircle,
  Users,
  X,
  type LucideIcon,
} from "lucide-react";
import { ApiError } from "../../api/errors";
import { cerrarSesion } from "../../api/sesion";
import { useApiMutation } from "../../api/useApiMutation";
import { useSesionActual } from "../useSesionActual";
import "./AppLayout.css";

const navigationIcons: Record<string, LucideIcon> = {
  "/": House,
  "/personas": Users,
  "/programas": GraduationCap,
  "/matricula": BookOpen,
  "/cuentas": UserCircle,
  "/solicitudes-cambio/bandeja": MessageSquareText,
  "/solicitudes-cambio": MessageSquareText,
  "/solicitudes-cambio/nueva": CalendarPlus,
  "/bloques": Layers,
  "/horarios": CalendarDays,
  "/mis-horarios": CalendarDays,
  "/revisiones": ListChecks,
  "/asistencia/registro": ClipboardCheck,
  "/asistencia/mi": ClipboardCheck,
  "/asistencia/consulta": ClipboardCheck,
  "/reportes": SlidersHorizontal,
  "/exportaciones": FileDown,
  "/aulas": Building2,
  "/disponibilidad": CalendarDays,
};

function AppLink({ to, end, children }: { to: string; end?: boolean; children: ReactNode }) {
  const Icon = navigationIcons[to] ?? House;
  return (
    <NavLink to={to} end={end}>
      <Icon size={18} strokeWidth={1.8} aria-hidden="true" />
      <span>{children}</span>
    </NavLink>
  );
}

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
              <CalendarDays size={21} strokeWidth={1.8} />
            </span>
            <div>
              <p className="app-name">Timeblock</p>
              <p className="app-brand-caption">GESTIÓN ACADÉMICA</p>
            </div>
          </div>
          <button
            className="app-menu-toggle"
            type="button"
            aria-expanded={menuAbierto}
            aria-controls="app-menu"
            onClick={() => setMenuAbierto((abierto) => !abierto)}
          >
            {menuAbierto ? (
              <X size={19} aria-hidden="true" />
            ) : (
              <Menu size={19} aria-hidden="true" />
            )}{" "}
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
                <AppLink to="/" end>
                  Inicio
                </AppLink>
              </li>
              {rol === "administrador" && (
                <li>
                  <AppLink to="/personas">Personas y perfiles</AppLink>
                </li>
              )}
              {rol === "administrador" && (
                <li>
                  <AppLink to="/programas">Programas y asignaturas</AppLink>
                </li>
              )}
              {rol === "administrador" && (
                <li>
                  <AppLink to="/matricula">Matrícula</AppLink>
                </li>
              )}
              {rol === "administrador" && (
                <li>
                  <AppLink to="/cuentas">Cuentas</AppLink>
                </li>
              )}
              {rol === "coordinador" && (
                <li>
                  <AppLink to="/solicitudes-cambio/bandeja">Solicitudes de cambio</AppLink>
                </li>
              )}
              {rol === "coordinador" && (
                <li>
                  <AppLink to="/bloques">Bloques de contenido</AppLink>
                </li>
              )}
              {(rol === "coordinador" || rol === "jefeDepartamento") && (
                <li>
                  <AppLink to="/horarios">Horarios</AppLink>
                </li>
              )}
              {rol === "estudiante" && (
                <li>
                  <AppLink to="/mis-horarios">Mis horarios</AppLink>
                </li>
              )}
              {(rol === "coordinador" || rol === "jefeDepartamento") && (
                <li>
                  <AppLink to="/revisiones">Revisiones</AppLink>
                </li>
              )}
              {rol === "coordinador" && (
                <li>
                  <AppLink to="/asistencia/registro">Asistencia</AppLink>
                </li>
              )}
              {rol === "estudiante" && (
                <>
                  <li>
                    <AppLink to="/asistencia/mi">Mi asistencia</AppLink>
                  </li>
                  <li>
                    <AppLink to="/solicitudes-cambio" end>
                      Mis solicitudes de cambio
                    </AppLink>
                  </li>
                  <li>
                    <AppLink to="/solicitudes-cambio/nueva">Solicitar cambio de horario</AppLink>
                  </li>
                </>
              )}
              {rol === "jefeDepartamento" && (
                <li>
                  <AppLink to="/asistencia/consulta">Consulta de asistencia</AppLink>
                </li>
              )}
              {(rol === "coordinador" || rol === "jefeDepartamento") && (
                <li>
                  <AppLink to="/reportes">Reportes</AppLink>
                </li>
              )}
              {rol && (
                <li>
                  <AppLink to="/exportaciones">Exportaciones</AppLink>
                </li>
              )}
              {rol && (
                <li>
                  <AppLink to="/aulas">Aulas</AppLink>
                </li>
              )}
              {rol && (
                <li>
                  <AppLink to="/disponibilidad">Disponibilidad</AppLink>
                </li>
              )}
            </ul>
          </nav>

          {sesion.status === "success" && (
            <div className="app-session">
              <div className="app-user-summary">
                <span className="app-user-avatar" aria-hidden="true">
                  {(sesion.data.nombre ?? sesion.data.usuario).trim().charAt(0).toLocaleUpperCase()}
                </span>
                <div>
                  <p className="app-user">{sesion.data.nombre ?? sesion.data.usuario}</p>
                  <p className="app-user-role">
                    {rol === "jefeDepartamento"
                      ? "Jefatura de departamento"
                      : rol === "administrador"
                        ? "Administración"
                        : rol === "coordinador"
                          ? "Coordinación académica"
                          : "Estudiante"}
                  </p>
                </div>
              </div>
              <NavLink to="/cuenta" className="btn">
                <UserCircle size={16} aria-hidden="true" /> Mi cuenta
              </NavLink>
              <button
                type="button"
                className="btn"
                onClick={salir}
                disabled={cerrar.state.status === "loading"}
              >
                <LogOut size={16} aria-hidden="true" /> Cerrar sesión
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
