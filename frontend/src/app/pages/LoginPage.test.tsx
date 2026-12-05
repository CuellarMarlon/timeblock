import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { LoginPage } from "./LoginPage";

const mocks = vi.hoisted(() => ({ obtenerSesion: vi.fn(), iniciarSesion: vi.fn() }));

vi.mock("../../api/sesion", () => ({
  obtenerSesion: mocks.obtenerSesion,
  iniciarSesion: mocks.iniciarSesion,
}));

const sesion = {
  cuentaId: "c1",
  usuario: "ana",
  rol: "coordinador",
  personaId: "p1",
  nombre: "Ana",
};

function renderLogin(estado?: unknown) {
  return render(
    <MemoryRouter initialEntries={[{ pathname: "/login", state: estado }]}>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/" element={<p>Pantalla de inicio</p>} />
      </Routes>
    </MemoryRouter>,
  );
}

async function llenar(user: ReturnType<typeof userEvent.setup>, usuario: string, clave: string) {
  await user.type(await screen.findByLabelText("Usuario"), usuario);
  await user.type(screen.getByLabelText("Contraseña"), clave);
}

describe("LoginPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.obtenerSesion.mockRejectedValue(new ApiError(401));
  });

  it("muestra que se está comprobando la sesión", async () => {
    mocks.obtenerSesion.mockReturnValue(new Promise(() => {}));
    renderLogin();

    expect(await screen.findByText("Comprobando sesión…")).toBeInTheDocument();
    expect(screen.queryByLabelText("Usuario")).not.toBeInTheDocument();
  });

  it("muestra el formulario con la contraseña oculta", async () => {
    renderLogin();

    expect(await screen.findByLabelText("Usuario")).toBeInTheDocument();
    expect(screen.getByLabelText("Contraseña")).toHaveAttribute("type", "password");
  });

  it("va al inicio si ya hay una sesión válida", async () => {
    mocks.obtenerSesion.mockResolvedValue(sesion);
    renderLogin();

    expect(await screen.findByText("Pantalla de inicio")).toBeInTheDocument();
  });

  it("muestra el aviso que llega desde otra pantalla", async () => {
    renderLogin({ aviso: "Has cerrado sesión." });

    expect(await screen.findByText("Has cerrado sesión.")).toBeInTheDocument();
  });

  it("valida los campos sin llamar a la API", async () => {
    const user = userEvent.setup();
    renderLogin();

    await user.click(await screen.findByRole("button", { name: "Entrar" }));

    expect(screen.getByText("El usuario es obligatorio.")).toBeInTheDocument();
    expect(screen.getByText("La contraseña es obligatoria.")).toBeInTheDocument();
    expect(mocks.iniciarSesion).not.toHaveBeenCalled();
  });

  it("inicia sesión con el usuario sin espacios y va al inicio", async () => {
    const user = userEvent.setup();
    mocks.iniciarSesion.mockResolvedValue(sesion);
    renderLogin();

    await llenar(user, "  ana ", "Clave-12345");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(mocks.iniciarSesion).toHaveBeenCalledWith({ usuario: "ana", contrasena: "Clave-12345" });
    expect(await screen.findByText("Pantalla de inicio")).toBeInTheDocument();
  });

  it("muestra un mensaje propio con credenciales inválidas y vacía la contraseña", async () => {
    const user = userEvent.setup();
    mocks.iniciarSesion.mockRejectedValue(new ApiError(401));
    renderLogin();

    await llenar(user, "ana", "mala");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Usuario o contraseña incorrectos, o la cuenta no está activa.",
    );
    expect(screen.getByLabelText("Contraseña")).toHaveValue("");
    expect(screen.getByLabelText("Usuario")).toHaveValue("ana");
  });

  it("muestra el error de la API cuando ya hay otra sesión abierta (409)", async () => {
    const user = userEvent.setup();
    mocks.iniciarSesion.mockRejectedValue(
      new ApiError(409, { status: 409, detail: "Ya hay una sesión abierta." }),
    );
    renderLogin();

    await llenar(user, "ana", "Clave-12345");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(await screen.findByText("Ya hay una sesión abierta.")).toBeInTheDocument();
  });

  it("bloquea el botón mientras se inicia sesión", async () => {
    const user = userEvent.setup();
    mocks.iniciarSesion.mockReturnValue(new Promise(() => {}));
    renderLogin();

    await llenar(user, "ana", "Clave-12345");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(await screen.findByRole("button", { name: "Entrando…" })).toBeDisabled();
  });
});
