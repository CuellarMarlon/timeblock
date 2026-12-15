import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { CuentaPage } from "./CuentaPage";

const mocks = vi.hoisted(() => ({
  obtenerSesion: vi.fn(),
  cambiarContrasena: vi.fn(),
  obtenerPersona: vi.fn(),
}));

vi.mock("../../api/sesion", () => ({
  obtenerSesion: mocks.obtenerSesion,
  cambiarContrasena: mocks.cambiarContrasena,
}));

vi.mock("../../api/persons", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/persons")>()),
  obtenerPersona: mocks.obtenerPersona,
}));

const administrador = {
  cuentaId: "a1",
  usuario: "admin",
  rol: "administrador",
  personaId: null,
  nombre: null,
};

const estudiante = {
  cuentaId: "c2",
  usuario: "luis",
  rol: "estudiante",
  personaId: "p2",
  nombre: "Luis",
};

function Login() {
  const aviso = (useLocation().state as { aviso?: string } | null)?.aviso;
  return <p>Inicio de sesión. {aviso}</p>;
}

function renderPagina() {
  return render(
    <MemoryRouter initialEntries={["/cuenta"]}>
      <Routes>
        <Route path="/cuenta" element={<CuentaPage />} />
        <Route path="/login" element={<Login />} />
      </Routes>
    </MemoryRouter>,
  );
}

async function llenar(
  user: ReturnType<typeof userEvent.setup>,
  actual: string,
  nueva: string,
  repetida: string,
) {
  await user.type(await screen.findByLabelText("Contraseña actual"), actual);
  await user.type(screen.getByLabelText("Nueva contraseña"), nueva);
  await user.type(screen.getByLabelText("Repite la nueva contraseña"), repetida);
}

describe("CuentaPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.obtenerSesion.mockResolvedValue(administrador);
  });

  it("muestra que se está cargando la cuenta", async () => {
    mocks.obtenerSesion.mockReturnValue(new Promise(() => {}));
    renderPagina();

    expect(await screen.findByText("Cargando tu cuenta…")).toBeInTheDocument();
  });

  it("muestra el error de la API y permite reintentar", async () => {
    const user = userEvent.setup();
    mocks.obtenerSesion
      .mockRejectedValueOnce(new ApiError(500))
      .mockResolvedValueOnce(administrador);
    renderPagina();

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Reintentar" }));

    expect(await screen.findByText("Administrador")).toBeInTheDocument();
  });

  it("muestra los datos del administrador sin consultar ninguna persona", async () => {
    renderPagina();

    expect(await screen.findByText("admin")).toBeInTheDocument();
    expect(screen.getByText("Administrador")).toBeInTheDocument();
    expect(mocks.obtenerPersona).not.toHaveBeenCalled();
  });

  it("muestra edad y grupo de un estudiante", async () => {
    mocks.obtenerSesion.mockResolvedValue(estudiante);
    mocks.obtenerPersona.mockResolvedValue({
      id: "p2",
      nombre: "Luis",
      perfil: { tipo: "estudiante", edad: 20, grupo: "C311", coordinadorId: "x" },
    });
    renderPagina();

    expect(await screen.findByText("C311")).toBeInTheDocument();
    expect(screen.getByText("20")).toBeInTheDocument();
    expect(mocks.obtenerPersona.mock.calls[0][0]).toBe("p2");
  });

  it("valida las contraseñas sin llamar a la API", async () => {
    const user = userEvent.setup();
    renderPagina();

    await user.click(await screen.findByRole("button", { name: "Cambiar contraseña" }));
    expect(screen.getByText("La contraseña actual es obligatoria.")).toBeInTheDocument();
    expect(screen.getByText("La nueva contraseña es obligatoria.")).toBeInTheDocument();

    await llenar(user, "Actual-123", "Nueva-123", "Otra-123");
    await user.click(screen.getByRole("button", { name: "Cambiar contraseña" }));

    expect(screen.getByText("Las contraseñas no coinciden.")).toBeInTheDocument();
    expect(mocks.cambiarContrasena).not.toHaveBeenCalled();
  });

  it("cambia la contraseña y lleva al inicio de sesión con un aviso", async () => {
    const user = userEvent.setup();
    mocks.cambiarContrasena.mockResolvedValue(undefined);
    renderPagina();

    await llenar(user, "Actual-123", "Nueva-123", "Nueva-123");
    await user.click(screen.getByRole("button", { name: "Cambiar contraseña" }));

    expect(mocks.cambiarContrasena).toHaveBeenCalledWith({
      actual: "Actual-123",
      nueva: "Nueva-123",
    });
    expect(
      await screen.findByText(/Contraseña cambiada. Inicia sesión con la nueva./),
    ).toBeInTheDocument();
  });

  it("muestra el error de la API y vacía los campos", async () => {
    const user = userEvent.setup();
    mocks.cambiarContrasena.mockRejectedValue(
      new ApiError(400, { status: 400, detail: "La contraseña actual no es correcta." }),
    );
    renderPagina();

    await llenar(user, "Mala-123", "Nueva-123", "Nueva-123");
    await user.click(screen.getByRole("button", { name: "Cambiar contraseña" }));

    expect(await screen.findByText("La contraseña actual no es correcta.")).toBeInTheDocument();
    expect(screen.getByLabelText("Contraseña actual")).toHaveValue("");
    expect(screen.getByLabelText("Nueva contraseña")).toHaveValue("");
    expect(screen.getByLabelText("Repite la nueva contraseña")).toHaveValue("");
  });
});
