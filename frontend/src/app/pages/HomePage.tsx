import { Link } from "react-router-dom";
import { useSesionActual } from "../useSesionActual";
import "./ProgramasPage.css";

export function HomePage() {
  const sesion = useSesionActual();
  const rol = sesion.status === "success" ? sesion.data.rol : null;
  const accesos =
    rol === "administrador"
      ? [
          { to: "/personas", label: "Personas y perfiles" },
          { to: "/programas", label: "Programas y asignaturas" },
          { to: "/matricula", label: "Matrícula" },
        ]
      : rol === "estudiante"
        ? [
            { to: "/mis-horarios", label: "Mis horarios" },
            { to: "/asistencia/mi", label: "Mi asistencia" },
            { to: "/solicitudes-cambio", label: "Mis solicitudes" },
          ]
        : rol === "coordinador" || rol === "jefeDepartamento"
          ? [
              { to: "/horarios", label: "Horarios" },
              { to: "/revisiones", label: "Revisiones" },
              { to: "/reportes", label: "Reportes" },
            ]
          : [];
  return (
    <section className="module">
      <header>
        <h1>Bienvenido a Timeblock</h1>
        <p>Sistema para la gestión de horarios docentes.</p>
      </header>
      {accesos.length > 0 && (
        <section className="module-panel" aria-label="Accesos rápidos">
          <h2>Accesos rápidos</h2>
          <div className="home-actions">
            {accesos.map((acceso) => (
              <Link key={acceso.to} className="btn" to={acceso.to}>
                {acceso.label}
              </Link>
            ))}
          </div>
        </section>
      )}
    </section>
  );
}
