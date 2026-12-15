import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { AppLayout } from "./AppLayout";

const mocks = vi.hoisted(() => ({ obtenerSesion: vi.fn(), cerrarSesion: vi.fn() }));

vi.mock("../../api/sesion", () => ({
  obtenerSesion: mocks.obtenerSesion,
  cerrarSesion: mocks.cerrarSesion,
}));

function sesion(rol: string) {
  return { cuentaId: "c1", usuario: "usuario", rol, personaId: null, nombre: null };
}

function Login() {
  const aviso = (useLocation().state as { aviso?: string } | null)?.aviso;
  return <p>Inicio de sesión. {aviso}</p>;
}

function renderLayout() {
  return render(
    <MemoryRouter initialEntries={["/"]}>
      <Routes>
        <Route path="/login" element={<Login />} />
        <Route element={<AppLayout />}>
          <Route index element={<p>Contenido de prueba</p>} />
          <Route path="cuenta" element={<p>Pantalla de cuenta</p>} />
        </Route>
      </Routes>
    </MemoryRouter>,
  );
}

describe("AppLayout con sesión", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.obtenerSesion.mockResolvedValue(sesion("administrador"));
  });

  it("lleva al inicio de sesión con un aviso cuando no hay sesión", async () => {
    mocks.obtenerSesion.mockRejectedValue(new ApiError(401));
    renderLayout();

    expect(
      await screen.findByText("Inicio de sesión. Inicia sesión para continuar."),
    ).toBeInTheDocument();
    expect(screen.queryByText("Contenido de prueba")).not.toBeInTheDocument();
  });

  it("no redirige ante otros errores de la API", async () => {
    mocks.obtenerSesion.mockRejectedValue(new ApiError(500));
    renderLayout();

    expect(await screen.findByText("Contenido de prueba")).toBeInTheDocument();
    expect(screen.queryByText(/Inicio de sesión\./)).not.toBeInTheDocument();
  });

  it("muestra los enlaces del administrador", async () => {
    renderLayout();

    expect(await screen.findByRole("link", { name: "Cuentas" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Personas y perfiles" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Bloques de contenido" })).not.toBeInTheDocument();
  });

  it("muestra los enlaces del coordinador y no los del administrador", async () => {
    mocks.obtenerSesion.mockResolvedValue(sesion("coordinador"));
    renderLayout();

    expect(await screen.findByRole("link", { name: "Bloques de contenido" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Horarios" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Cuentas" })).not.toBeInTheDocument();
  });

  it.each(["estudiante", "jefeDepartamento"])(
    "al rol %s no le muestra la gestión de cuentas ni de personas",
    async (rol) => {
      mocks.obtenerSesion.mockResolvedValue(sesion(rol));
      renderLayout();

      expect(await screen.findByRole("link", { name: "Disponibilidad" })).toBeInTheDocument();
      expect(screen.queryByRole("link", { name: "Cuentas" })).not.toBeInTheDocument();
      expect(screen.queryByRole("link", { name: "Personas y perfiles" })).not.toBeInTheDocument();
    },
  );

  it("abre Mi cuenta sin cerrar la sesión", async () => {
    const user = userEvent.setup();
    renderLayout();

    await user.click(await screen.findByRole("link", { name: "Mi cuenta" }));

    expect(await screen.findByText("Pantalla de cuenta")).toBeInTheDocument();
    expect(mocks.cerrarSesion).not.toHaveBeenCalled();
  });

  it("cierra la sesión y vuelve al inicio de sesión con un aviso", async () => {
    const user = userEvent.setup();
    mocks.cerrarSesion.mockResolvedValue(undefined);
    renderLayout();

    await user.click(await screen.findByRole("button", { name: "Cerrar sesión" }));

    expect(mocks.cerrarSesion).toHaveBeenCalledTimes(1);
    expect(await screen.findByText("Inicio de sesión. Has cerrado sesión.")).toBeInTheDocument();
  });

  it("avisa si no se pudo cerrar la sesión y se queda en la pantalla", async () => {
    const user = userEvent.setup();
    mocks.cerrarSesion.mockRejectedValue(new ApiError(500));
    renderLayout();

    await user.click(await screen.findByRole("button", { name: "Cerrar sesión" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("No se pudo cerrar la sesión.");
    expect(screen.getByText("Contenido de prueba")).toBeInTheDocument();
  });
});
