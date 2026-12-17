import { Link } from "react-router-dom";
import {
  ArrowUpRight,
  BookOpen,
  CalendarDays,
  ClipboardCheck,
  FileBarChart,
  FileCheck2,
  GraduationCap,
  ListChecks,
  UsersRound,
} from "lucide-react";
import { useSesionActual } from "../useSesionActual";
import "./HomePage.css";

export function HomePage() {
  const sesion = useSesionActual();
  const rol = sesion.status === "success" ? sesion.data.rol : null;
  const accesos =
    rol === "administrador"
      ? [
          {
            to: "/personas",
            label: "Personas y perfiles",
            description: "Consulta y gestiona personas y perfiles.",
            icon: UsersRound,
          },
          {
            to: "/programas",
            label: "Programas y asignaturas",
            description: "Organiza la oferta académica y sus asignaturas.",
            icon: BookOpen,
          },
          {
            to: "/matricula",
            label: "Matrícula",
            description: "Gestiona la matrícula de estudiantes.",
            icon: GraduationCap,
          },
        ]
      : rol === "estudiante"
        ? [
            {
              to: "/mis-horarios",
              label: "Mis horarios",
              description: "Consulta tus horarios académicos.",
              icon: CalendarDays,
            },
            {
              to: "/asistencia/mi",
              label: "Mi asistencia",
              description: "Consulta tus registros de asistencia.",
              icon: ClipboardCheck,
            },
            {
              to: "/solicitudes-cambio",
              label: "Mis solicitudes",
              description: "Consulta tus solicitudes de cambio.",
              icon: FileCheck2,
            },
          ]
        : rol === "coordinador" || rol === "jefeDepartamento"
          ? [
              {
                to: "/horarios",
                label: "Horarios",
                description: "Consulta y gestiona los horarios docentes.",
                icon: CalendarDays,
              },
              {
                to: "/revisiones",
                label: "Revisiones",
                description: "Accede a las revisiones de horarios.",
                icon: ListChecks,
              },
              {
                to: "/reportes",
                label: "Reportes",
                description: "Consulta la información en reportes.",
                icon: FileBarChart,
              },
            ]
          : [];
  return (
    <section className="home-page">
      <header className="home-hero">
        <div className="home-hero-content">
          <span className="home-eyebrow">
            Timeblock <span aria-hidden="true">/</span> Inicio
          </span>
          <h1>Bienvenido a Timeblock</h1>
          <p>Sistema para la gestión de horarios docentes.</p>
        </div>
        <div className="home-hero-mark" aria-hidden="true">
          <CalendarDays size={64} strokeWidth={1.1} />
          <span>Gestión académica</span>
        </div>
      </header>
      {accesos.length > 0 && (
        <section className="home-access" aria-label="Accesos rápidos">
          <div className="home-section-heading">
            <div>
              <span className="home-section-kicker">Tu espacio de trabajo</span>
              <h2>Accesos rápidos</h2>
            </div>
            <p>Selecciona una opción para comenzar.</p>
          </div>
          <div className="home-cards">
            {accesos.map((acceso) => {
              const Icon = acceso.icon;
              return (
                <Link
                  key={acceso.to}
                  className="home-card"
                  to={acceso.to}
                  aria-label={acceso.label}
                >
                  <span className="home-card-top" aria-hidden="true">
                    <span className="home-card-icon">
                      <Icon size={22} />
                    </span>
                    <ArrowUpRight className="home-card-arrow" size={20} />
                  </span>
                  <span className="home-card-title">{acceso.label}</span>
                  <span className="home-card-description">{acceso.description}</span>
                  <span className="home-card-action">
                    Ir al módulo <span aria-hidden="true">→</span>
                  </span>
                </Link>
              );
            })}
          </div>
        </section>
      )}
    </section>
  );
}
