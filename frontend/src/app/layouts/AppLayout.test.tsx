import { afterEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { AppLayout } from "./AppLayout";

const mocks = vi.hoisted(() => ({ sesion: vi.fn() }));
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
afterEach(() => vi.clearAllMocks());

function renderLayout() {
  return render(
    <MemoryRouter>
      <AppLayout />
    </MemoryRouter>,
  );
}

describe("navegación de solicitudes de cambio", () => {
  it("abre el menú y lo cierra al elegir un enlace", async () => {
    const user = userEvent.setup();
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { cuentaId: "cu1", usuario: "ana", rol: "estudiante", personaId: "e1", nombre: "Ana" },
    });
    renderLayout();
    const menu = screen.getByRole("button", { name: "Menú" });
    expect(menu).toHaveAttribute("aria-expanded", "false");
    await user.click(menu);
    expect(menu).toHaveAttribute("aria-expanded", "true");
    await user.click(screen.getByRole("link", { name: "Mis horarios" }));
    expect(menu).toHaveAttribute("aria-expanded", "false");
  });

  it("muestra al estudiante los accesos a crear y consultar sus solicitudes", () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { cuentaId: "cu1", usuario: "ana", rol: "estudiante", personaId: "e1", nombre: "Ana" },
    });
    renderLayout();
    expect(screen.getByRole("link", { name: "Mis solicitudes de cambio" })).toHaveAttribute(
      "href",
      "/solicitudes-cambio",
    );
    expect(screen.getByRole("link", { name: "Solicitar cambio de horario" })).toHaveAttribute(
      "href",
      "/solicitudes-cambio/nueva",
    );
    expect(screen.queryByRole("link", { name: "Solicitudes de cambio" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Exportaciones" })).toHaveAttribute(
      "href",
      "/exportaciones",
    );
  });

  it("muestra al coordinador únicamente el acceso a su bandeja", () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: {
        cuentaId: "cu2",
        usuario: "coord",
        rol: "coordinador",
        personaId: "c1",
        nombre: "Coordinador",
      },
    });
    renderLayout();
    expect(screen.getByRole("link", { name: "Solicitudes de cambio" })).toHaveAttribute(
      "href",
      "/solicitudes-cambio/bandeja",
    );
    expect(
      screen.queryByRole("link", { name: "Mis solicitudes de cambio" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Solicitar cambio de horario" }),
    ).not.toBeInTheDocument();
  });
});
