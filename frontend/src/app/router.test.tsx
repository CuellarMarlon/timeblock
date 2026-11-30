import { describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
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
  { link: "Aulas", href: "/aulas", rol: "administrador" },
];

describe("navegación", () => {
  it.each(modules)("el enlace $link apunta a $href", ({ link, href, rol }) => {
    renderAt("/", rol);

    expect(screen.getByRole("link", { name: link })).toHaveAttribute("href", href);
  });

  it.each(modules)("al pulsar $link se abre su página", async ({ link, rol }) => {
    const user = userEvent.setup();
    renderAt("/", rol);

    await user.click(screen.getByRole("link", { name: link }));

    expect(screen.getByRole("heading", { level: 1, name: link })).toBeInTheDocument();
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

  it("no muestra administración a un estudiante ni bloques a un jefe", () => {
    const { unmount } = renderAt("/", "estudiante");
    expect(screen.queryByRole("link", { name: "Personas y perfiles" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Bloques de contenido" })).not.toBeInTheDocument();
    unmount();
    renderAt("/", "jefeDepartamento");
    expect(screen.queryByRole("link", { name: "Bloques de contenido" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Horarios" })).toBeInTheDocument();
  });
});
