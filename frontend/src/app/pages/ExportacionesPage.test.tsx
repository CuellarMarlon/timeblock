import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { ExportacionesPage } from "./ExportacionesPage";

const mocks = vi.hoisted(() => ({ sesion: vi.fn() }));
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
afterEach(() => vi.clearAllMocks());

describe("ExportacionesPage", () => {
  it.each([
    ["estudiante", ["Aulas", "Matrículas"]],
    ["administrador", ["Personas", "Cuentas", "Programas", "Asignaturas", "Aulas", "Matrículas"]],
    ["coordinador", ["Personas", "Programas", "Asignaturas", "Aulas", "Matrículas"]],
    ["jefeDepartamento", ["Personas", "Programas", "Asignaturas", "Aulas"]],
  ])("muestra solo las exportaciones autorizadas al perfil %s", (rol, permitidos) => {
    mocks.sesion.mockReturnValue({ status: "success", data: { rol, personaId: "p1" } });
    render(<ExportacionesPage />);
    expect(screen.getByRole("heading", { name: "Mis datos" })).toBeInTheDocument();
    for (const recurso of permitidos)
      expect(screen.getByRole("heading", { name: recurso })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Reportes" })).not.toBeInTheDocument();
  });

  it.each([
    ["estudiante", /matrículas, horarios, asistencias y solicitudes de cambio/],
    ["coordinador", /autorizaciones por programa/],
    ["administrador", /Datos de tu cuenta y perfil, cuando estén disponibles/],
    ["jefeDepartamento", /Datos de tu cuenta y perfil, cuando estén disponibles/],
  ])("explica el contenido personal para %s", (rol, contenido) => {
    mocks.sesion.mockReturnValue({ status: "success", data: { rol, personaId: "p1" } });
    render(<ExportacionesPage />);
    expect(screen.getByText(contenido)).toBeInTheDocument();
  });
});
