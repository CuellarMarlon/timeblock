import { describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { routes } from "./router";

const mocks = vi.hoisted(() => ({ sesion: vi.fn() }));
vi.mock("./useSesionActual", () => ({ useSesionActual: mocks.sesion }));

/** Renderiza la aplicación con las rutas reales, empezando en `path`. */
function renderAt(path: string, rol = "administrador") {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: { rol, personaId: "c1", nombre: "Ana" },
  });
  const memoryRouter = createMemoryRouter(routes, { initialEntries: [path] });
  return render(<RouterProvider router={memoryRouter} />);
}

const modules = [
  { link: "Personas y perfiles", href: "/personas", rol: "administrador" },
  { link: "Programas y asignaturas", href: "/programas", rol: "administrador" },
  { link: "Matrícula", href: "/matricula", rol: "administrador" },
  { link: "Bloques de contenido", href: "/bloques", rol: "coordinador" },
  { link: "Horarios", href: "/horarios", rol: "coordinador" },
  { link: "Reportes", href: "/reportes", rol: "coordinador" },
  { link: "Exportaciones", href: "/exportaciones", rol: "administrador" },
  { link: "Aulas", href: "/aulas", rol: "administrador" },
];

describe("navegación", () => {
  it.each(modules)("el enlace $link apunta a $href", ({ link, href, rol }) => {
    renderAt("/", rol);
    expect(
      within(screen.getByRole("navigation", { name: "Navegación principal" })).getByRole("link", {
        name: link,
      }),
    ).toHaveAttribute("href", href);
  });

  it.each(modules)("al pulsar $link se abre su página", async ({ link, rol }) => {
    const user = userEvent.setup();
    renderAt("/", rol);
    await user.click(
      within(screen.getByRole("navigation", { name: "Navegación principal" })).getByRole("link", {
        name: link,
      }),
    );
    expect(screen.getByRole("heading", { level: 1, name: link })).toBeInTheDocument();
  });

  it("muestra la navegación de asistencia según el perfil", () => {
    const { unmount } = renderAt("/", "coordinador");
    expect(screen.getByRole("link", { name: "Asistencia" })).toHaveAttribute(
      "href",
      "/asistencia/registro",
    );
    unmount();

    const estudiante = renderAt("/", "estudiante");
    expect(
      within(screen.getByRole("navigation", { name: "Navegación principal" })).getByRole("link", {
        name: "Mi asistencia",
      }),
    ).toHaveAttribute("href", "/asistencia/mi");
    expect(screen.queryByRole("link", { name: "Asistencia" })).not.toBeInTheDocument();
    estudiante.unmount();

    renderAt("/", "jefeDepartamento");
    expect(screen.getByRole("link", { name: "Consulta de asistencia" })).toHaveAttribute(
      "href",
      "/asistencia/consulta",
    );
  });

  it("marca como activo el enlace de la sección actual", () => {
    renderAt("/horarios", "coordinador");
    expect(screen.getByRole("link", { name: "Horarios" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("link", { name: "Inicio" })).not.toHaveAttribute("aria-current");
  });

  it("muestra la página de no encontrado en rutas inexistentes", () => {
    renderAt("/ruta-que-no-existe");
    expect(screen.queryByRole("heading", { name: "Horarios" })).not.toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Navegación principal" })).toBeInTheDocument();
  });

  it("lleva de los horarios a la pantalla de generación y de vuelta", async () => {
    const user = userEvent.setup();
    renderAt("/horarios");
    await user.click(screen.getByRole("link", { name: "Generar horario" }));
    expect(screen.getByRole("heading", { level: 1, name: "Generar horario" })).toBeInTheDocument();
    await user.click(screen.getByRole("link", { name: "Volver a los horarios" }));
    expect(screen.getByRole("heading", { level: 1, name: "Horarios" })).toBeInTheDocument();
  });

  it("abre la corrección de un horario concreto", () => {
    renderAt("/horarios/h1/corregir", "coordinador");
    expect(screen.getByRole("heading", { level: 1, name: "Corregir horario" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Volver al horario" })).toHaveAttribute(
      "href",
      "/horarios/h1",
    );
  });

  it("abre la regeneración de un horario concreto y su enlace de vuelta", () => {
    renderAt("/horarios/h1/regenerar");
    expect(
      screen.getByRole("heading", { level: 1, name: "Regenerar horario" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "← Volver al horario" })).toHaveAttribute(
      "href",
      "/horarios/h1",
    );
  });

  it("no muestra administración a un estudiante ni bloques a un jefe", () => {
    const { unmount } = renderAt("/", "estudiante");
    expect(screen.queryByRole("link", { name: "Personas y perfiles" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Bloques de contenido" })).not.toBeInTheDocument();
    unmount();
    renderAt("/", "jefeDepartamento");
    expect(screen.queryByRole("link", { name: "Bloques de contenido" })).not.toBeInTheDocument();
    expect(
      within(screen.getByRole("navigation", { name: "Navegación principal" })).getByRole("link", {
        name: "Horarios",
      }),
    ).toBeInTheDocument();
  });
});
