import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import { CuentasPage } from "./CuentasPage";

const mocks = vi.hoisted(() => ({
  obtenerSesion: vi.fn(),
  crearCuenta: vi.fn(),
  obtenerCuenta: vi.fn(),
  cambiarEstadoCuenta: vi.fn(),
  restablecerContrasena: vi.fn(),
  listarPersonas: vi.fn(),
}));

vi.mock("../../api/sesion", () => ({ obtenerSesion: mocks.obtenerSesion }));

vi.mock("../../api/cuentas", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/cuentas")>()),
  crearCuenta: mocks.crearCuenta,
  obtenerCuenta: mocks.obtenerCuenta,
  cambiarEstadoCuenta: mocks.cambiarEstadoCuenta,
  restablecerContrasena: mocks.restablecerContrasena,
}));

vi.mock("../../api/persons", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/persons")>()),
  listarPersonas: mocks.listarPersonas,
}));

const administrador = {
  cuentaId: "admin1",
  usuario: "admin",
  rol: "administrador",
  personaId: null,
  nombre: null,
};

const luis = {
  id: "p1",
  nombre: "Luis",
  perfil: { tipo: "estudiante", edad: 20, grupo: "C311", coordinadorId: "c1" },
};

const cuentaActiva = {
  id: "c1",
  usuario: "luis",
  personaId: "p1",
  activa: true,
  esAdministradora: false,
};

function pagina(items: unknown[]) {
  return { items, page: 1, pageSize: 100, totalItems: items.length };
}

function renderPagina() {
  return render(<CuentasPage />);
}

async function llenarYCrear(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(await screen.findByLabelText("Persona"), "p1");
  await user.type(screen.getByLabelText("Usuario"), "luis");
  await user.type(screen.getByLabelText("Contraseña inicial"), "Luis-12345");
  await user.click(screen.getByRole("button", { name: "Crear cuenta" }));
}

async function abrirGestion(user: ReturnType<typeof userEvent.setup>) {
  renderPagina();
  await user.type(await screen.findByLabelText("Identificador de la cuenta"), "c1");
  await user.click(screen.getByRole("button", { name: "Consultar" }));
  await screen.findByText("Gestionar cuenta");
}

describe("CuentasPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.obtenerSesion.mockResolvedValue(administrador);
    mocks.listarPersonas.mockResolvedValue(pagina([luis]));
    mocks.obtenerCuenta.mockResolvedValue(cuentaActiva);
  });

  describe("crear cuenta", () => {
    it("muestra las personas disponibles y el campo de contraseña oculto", async () => {
      renderPagina();

      expect(await screen.findByRole("option", { name: "Luis" })).toBeInTheDocument();
      expect(screen.getByLabelText("Contraseña inicial")).toHaveAttribute("type", "password");
    });

    it("muestra el estado vacío si no hay personas", async () => {
      mocks.listarPersonas.mockResolvedValue(pagina([]));
      renderPagina();

      expect(
        await screen.findByText("Primero registra una persona para poder crearle una cuenta."),
      ).toBeInTheDocument();
    });

    it("muestra el error de la API al cargar las personas y permite reintentar", async () => {
      const user = userEvent.setup();
      mocks.listarPersonas
        .mockRejectedValueOnce(new ApiError(500))
        .mockResolvedValueOnce(pagina([luis]));
      renderPagina();

      expect(await screen.findByRole("alert")).toBeInTheDocument();
      await user.click(screen.getByRole("button", { name: "Reintentar" }));

      expect(await screen.findByRole("option", { name: "Luis" })).toBeInTheDocument();
    });

    it("valida los campos obligatorios sin llamar a la API", async () => {
      const user = userEvent.setup();
      renderPagina();

      await user.click(await screen.findByRole("button", { name: "Crear cuenta" }));

      expect(screen.getByText("Selecciona una persona.")).toBeInTheDocument();
      expect(screen.getByText("El usuario es obligatorio.")).toBeInTheDocument();
      expect(screen.getByText("La contraseña es obligatoria.")).toBeInTheDocument();
      expect(mocks.crearCuenta).not.toHaveBeenCalled();
    });

    it("crea la cuenta con los datos limpios, avisa y abre su gestión", async () => {
      const user = userEvent.setup();
      mocks.crearCuenta.mockResolvedValue({
        id: "c1",
        usuario: "luis",
        personaId: "p1",
        activa: true,
      });
      renderPagina();

      await llenarYCrear(user);

      expect(mocks.crearCuenta).toHaveBeenCalledWith({
        personaId: "p1",
        usuario: "luis",
        contrasena: "Luis-12345",
      });
      expect(await screen.findByText(/Cuenta «luis» creada correctamente/)).toBeInTheDocument();
      expect(await screen.findByText("Gestionar cuenta")).toBeInTheDocument();
      expect(mocks.obtenerCuenta.mock.calls[0][0]).toBe("c1");
    });

    it("vacía la contraseña tras enviar aunque la API responda con error", async () => {
      const user = userEvent.setup();
      mocks.crearCuenta.mockRejectedValue(
        new ApiError(409, { status: 409, detail: "La persona ya tiene una cuenta." }),
      );
      renderPagina();

      await llenarYCrear(user);

      expect(await screen.findByRole("alert")).toHaveTextContent("La persona ya tiene una cuenta.");
      expect(screen.getByLabelText("Contraseña inicial")).toHaveValue("");
      expect(screen.getByLabelText("Usuario")).toHaveValue("luis");
      expect(screen.queryByText("Gestionar cuenta")).not.toBeInTheDocument();
    });

    it("bloquea el botón mientras se crea la cuenta", async () => {
      const user = userEvent.setup();
      mocks.crearCuenta.mockReturnValue(new Promise(() => {}));
      renderPagina();

      await llenarYCrear(user);

      expect(await screen.findByRole("button", { name: "Creando…" })).toBeDisabled();
    });
  });

  describe("gestionar cuenta", () => {
    it("consulta la cuenta por su identificador y muestra su estado", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      expect(await screen.findByText("luis")).toBeInTheDocument();
      expect(screen.getByText("Activa")).toBeInTheDocument();
      expect(mocks.obtenerCuenta.mock.calls[0][0]).toBe("c1");
    });

    it("muestra el error de la API cuando la cuenta no existe", async () => {
      const user = userEvent.setup();
      mocks.obtenerCuenta.mockRejectedValue(new ApiError(404));
      renderPagina();

      await user.type(await screen.findByLabelText("Identificador de la cuenta"), "x");
      await user.click(screen.getByRole("button", { name: "Consultar" }));

      expect(await screen.findByText("El recurso solicitado no existe.")).toBeInTheDocument();
    });

    it("pide confirmación y desactiva la cuenta", async () => {
      const user = userEvent.setup();
      mocks.obtenerCuenta
        .mockResolvedValueOnce(cuentaActiva)
        .mockResolvedValue({ ...cuentaActiva, activa: false });
      mocks.cambiarEstadoCuenta.mockResolvedValue(undefined);
      await abrirGestion(user);

      await user.click(await screen.findByRole("button", { name: "Desactivar cuenta" }));
      expect(mocks.cambiarEstadoCuenta).not.toHaveBeenCalled();
      await user.click(screen.getByRole("button", { name: "Confirmar" }));

      expect(mocks.cambiarEstadoCuenta).toHaveBeenCalledWith("c1", false);
      expect(await screen.findByText(/Cuenta desactivada/)).toBeInTheDocument();
      expect(await screen.findByText("Desactivada")).toBeInTheDocument();
      expect(await screen.findByRole("button", { name: "Activar cuenta" })).toBeInTheDocument();
    });

    it("no cambia nada si se cancela la confirmación", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      await user.click(await screen.findByRole("button", { name: "Desactivar cuenta" }));
      await user.click(screen.getByRole("button", { name: "Cancelar" }));

      expect(mocks.cambiarEstadoCuenta).not.toHaveBeenCalled();
      expect(screen.getByRole("button", { name: "Desactivar cuenta" })).toBeInTheDocument();
    });

    it("muestra el error de la API al cambiar el estado", async () => {
      const user = userEvent.setup();
      mocks.cambiarEstadoCuenta.mockRejectedValue(new ApiError(404));
      await abrirGestion(user);

      await user.click(await screen.findByRole("button", { name: "Desactivar cuenta" }));
      await user.click(screen.getByRole("button", { name: "Confirmar" }));

      expect(await screen.findByRole("alert")).toHaveTextContent(
        "El recurso solicitado no existe.",
      );
    });

    it("valida la nueva contraseña sin llamar a la API", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      await user.click(await screen.findByRole("button", { name: "Restablecer contraseña" }));

      expect(screen.getByText("La nueva contraseña es obligatoria.")).toBeInTheDocument();
      expect(mocks.restablecerContrasena).not.toHaveBeenCalled();
    });

    it("restablece la contraseña, avisa y vacía el campo", async () => {
      const user = userEvent.setup();
      mocks.restablecerContrasena.mockResolvedValue(undefined);
      await abrirGestion(user);

      const campo = await screen.findByLabelText("Nueva contraseña");
      expect(campo).toHaveAttribute("type", "password");
      await user.type(campo, "Luis-99999");
      await user.click(screen.getByRole("button", { name: "Restablecer contraseña" }));

      expect(mocks.restablecerContrasena).toHaveBeenCalledWith("c1", "Luis-99999");
      expect(await screen.findByText(/Contraseña restablecida/)).toBeInTheDocument();
      expect(screen.getByLabelText("Nueva contraseña")).toHaveValue("");
    });

    it("muestra el error de la API al restablecer y vacía el campo", async () => {
      const user = userEvent.setup();
      mocks.restablecerContrasena.mockRejectedValue(
        new ApiError(400, { status: 400, detail: "Contraseña no válida." }),
      );
      await abrirGestion(user);

      await user.type(await screen.findByLabelText("Nueva contraseña"), "x");
      await user.click(screen.getByRole("button", { name: "Restablecer contraseña" }));

      expect(await screen.findByRole("alert")).toHaveTextContent("Contraseña no válida.");
      expect(screen.getByLabelText("Nueva contraseña")).toHaveValue("");
    });
  });

  describe("permisos", () => {
    it.each(["coordinador", "estudiante", "jefeDepartamento"])(
      "al rol %s le muestra que la operación no está permitida",
      async (rol) => {
        mocks.obtenerSesion.mockResolvedValue({ ...administrador, rol });
        renderPagina();

        expect(await screen.findByRole("alert")).toHaveTextContent(
          "La operación no está permitida.",
        );
        expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
        expect(mocks.listarPersonas).not.toHaveBeenCalled();
        expect(mocks.obtenerCuenta).not.toHaveBeenCalled();
      },
    );

    it("pide iniciar sesión cuando no hay sesión", async () => {
      mocks.obtenerSesion.mockRejectedValue(new ApiError(401));
      renderPagina();

      expect(await screen.findByRole("alert")).toHaveTextContent("Inicia sesión de nuevo.");
      expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
    });

    it("muestra que se están comprobando los permisos", async () => {
      mocks.obtenerSesion.mockReturnValue(new Promise(() => {}));
      renderPagina();

      expect(await screen.findByText("Comprobando permisos…")).toBeInTheDocument();
      expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
    });
  });
});
