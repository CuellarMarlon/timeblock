import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import { CuentasPage } from "./CuentasPage";

const mocks = vi.hoisted(() => ({
  obtenerSesion: vi.fn(),
  listarCuentas: vi.fn(),
  crearCuenta: vi.fn(),
  crearPersonaConCuenta: vi.fn(),
  obtenerCuenta: vi.fn(),
  cambiarEstadoCuenta: vi.fn(),
  restablecerContrasena: vi.fn(),
  listarPersonas: vi.fn(),
}));

vi.mock("../../api/sesion", () => ({ obtenerSesion: mocks.obtenerSesion }));

vi.mock("../../api/cuentas", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/cuentas")>()),
  listarCuentas: mocks.listarCuentas,
  crearCuenta: mocks.crearCuenta,
  crearPersonaConCuenta: mocks.crearPersonaConCuenta,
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
  perfil: { tipo: "estudiante", edad: 20, grupo: "C311", coordinadorId: "x1" },
  activo: true,
};

const cuentaLuis = {
  id: "c1",
  usuario: "luis",
  personaId: "p1",
  activa: true,
  esAdministradora: false,
};

function pagina(items: unknown[]) {
  return { items, page: 1, pageSize: 10, totalItems: items.length };
}

type Usuario = ReturnType<typeof userEvent.setup>;

async function abrirGestion(user: Usuario) {
  render(<CuentasPage />);
  await user.click(await screen.findByRole("button", { name: "Gestionar la cuenta luis" }));
  await screen.findByRole("heading", { name: "Gestionar cuenta" });
}

async function abrirCreacion(user: Usuario) {
  await user.click(await screen.findByRole("button", { name: "+ Nueva cuenta" }));
}

describe("CuentasPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.obtenerSesion.mockResolvedValue(administrador);
    mocks.listarPersonas.mockResolvedValue(pagina([luis]));
    mocks.listarCuentas.mockResolvedValue(pagina([cuentaLuis]));
    mocks.obtenerCuenta.mockResolvedValue(cuentaLuis);
  });

  describe("listado", () => {
    it("muestra primero el listado y la gestión, con la creación oculta hasta solicitarla", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      const listado = screen.getByRole("heading", { name: "Cuentas registradas" });
      const gestion = screen.getByRole("heading", { name: "Gestionar cuenta" });
      expect(
        listado.compareDocumentPosition(gestion) & Node.DOCUMENT_POSITION_FOLLOWING,
      ).toBeTruthy();
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
      expect(mocks.listarPersonas).not.toHaveBeenCalled();

      await abrirCreacion(user);
      expect(screen.getByRole("dialog", { name: "Nueva cuenta" })).toBeInTheDocument();
      expect(await screen.findByLabelText("Contraseña inicial")).toBeInTheDocument();
      await user.click(screen.getByRole("button", { name: "Cerrar" }));
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      expect(screen.getByRole("heading", { name: "Gestionar cuenta" })).toBeInTheDocument();
    });

    it("muestra las cuentas con su tipo y estado", async () => {
      render(<CuentasPage />);

      expect(await screen.findByRole("cell", { name: "luis" })).toBeInTheDocument();
      expect(screen.getByRole("cell", { name: "Académica" })).toBeInTheDocument();
    });

    it("muestra el estado vacío", async () => {
      mocks.listarCuentas.mockResolvedValue(pagina([]));
      render(<CuentasPage />);

      expect(await screen.findByText("Todavía no hay cuentas registradas.")).toBeInTheDocument();
    });

    it("muestra el error de la API y permite reintentar", async () => {
      const user = userEvent.setup();
      mocks.listarCuentas
        .mockRejectedValueOnce(new ApiError(500))
        .mockResolvedValueOnce(pagina([cuentaLuis]));
      render(<CuentasPage />);

      expect(await screen.findByRole("alert")).toBeInTheDocument();
      await user.click(screen.getByRole("button", { name: "Reintentar" }));

      expect(await screen.findByRole("cell", { name: "luis" })).toBeInTheDocument();
    });

    it("abre la gestión de la cuenta elegida sin escribir su identificador", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      expect(mocks.obtenerCuenta.mock.calls[0][0]).toBe("c1");
    });
  });

  describe("vincular una cuenta a una persona existente", () => {
    async function llenarYCrear(user: Usuario) {
      await abrirCreacion(user);
      await screen.findByRole("option", { name: "Luis" });
      await user.selectOptions(screen.getByLabelText("Persona"), "p1");
      await user.type(screen.getByLabelText("Usuario"), "luis");
      await user.type(screen.getByLabelText("Contraseña inicial"), "Luis-12345");
      await user.click(screen.getByRole("button", { name: "Crear cuenta" }));
    }

    it("oculta la contraseña y valida los campos sin llamar a la API", async () => {
      const user = userEvent.setup();
      render(<CuentasPage />);

      await abrirCreacion(user);
      expect(await screen.findByLabelText("Contraseña inicial")).toHaveAttribute(
        "type",
        "password",
      );
      await user.click(screen.getByRole("button", { name: "Crear cuenta" }));

      expect(screen.getByText("Selecciona una persona.")).toBeInTheDocument();
      expect(screen.getByText("El usuario es obligatorio.")).toBeInTheDocument();
      expect(screen.getByText("La contraseña es obligatoria.")).toBeInTheDocument();
      expect(mocks.crearCuenta).not.toHaveBeenCalled();
    });

    it("crea la cuenta, avisa y recarga el listado", async () => {
      const user = userEvent.setup();
      mocks.crearCuenta.mockResolvedValue({
        id: "c1",
        usuario: "luis",
        personaId: "p1",
        activa: true,
      });
      render(<CuentasPage />);

      await llenarYCrear(user);

      expect(mocks.crearCuenta).toHaveBeenCalledWith({
        personaId: "p1",
        usuario: "luis",
        contrasena: "Luis-12345",
      });
      expect(await screen.findByText(/Cuenta «luis» creada correctamente/)).toBeInTheDocument();
      await waitFor(() => expect(mocks.listarCuentas).toHaveBeenCalledTimes(2));
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      expect(await screen.findByRole("heading", { name: "Gestionar cuenta" })).toBeInTheDocument();
    });

    it("vacía la contraseña tras enviar aunque la API responda con error", async () => {
      const user = userEvent.setup();
      mocks.crearCuenta.mockRejectedValue(
        new ApiError(409, { status: 409, detail: "La persona ya tiene una cuenta." }),
      );
      render(<CuentasPage />);

      await llenarYCrear(user);

      expect(await screen.findByText("La persona ya tiene una cuenta.")).toBeInTheDocument();
      expect(screen.getByLabelText("Contraseña inicial")).toHaveValue("");
      expect(screen.getByLabelText("Usuario")).toHaveValue("luis");
    });

    it("busca personas por nombre y Enter en el buscador no envía el formulario", async () => {
      const user = userEvent.setup();
      render(<CuentasPage />);

      await abrirCreacion(user);
      await user.type(await screen.findByLabelText("Buscar persona"), "Mar{Enter}");

      await waitFor(() =>
        expect(mocks.listarPersonas).toHaveBeenLastCalledWith(
          { nombre: "Mar", page: 1, pageSize: 20 },
          expect.any(AbortSignal),
        ),
      );
      expect(screen.queryByText("Selecciona una persona.")).not.toBeInTheDocument();
      expect(mocks.crearCuenta).not.toHaveBeenCalled();
    });
  });

  describe("crear persona y cuenta a la vez", () => {
    async function abrirPestana(user: Usuario) {
      render(<CuentasPage />);
      await abrirCreacion(user);
      await user.click(await screen.findByRole("tab", { name: "Persona nueva" }));
    }

    it("valida los campos obligatorios sin llamar a la API", async () => {
      const user = userEvent.setup();
      await abrirPestana(user);

      await user.click(screen.getByRole("button", { name: "Crear persona y cuenta" }));

      expect(screen.getByText("El nombre es obligatorio.")).toBeInTheDocument();
      expect(screen.getByText("Selecciona un perfil.")).toBeInTheDocument();
      expect(screen.getByText("El usuario es obligatorio.")).toBeInTheDocument();
      expect(screen.getByText("La contraseña es obligatoria.")).toBeInTheDocument();
      expect(mocks.crearPersonaConCuenta).not.toHaveBeenCalled();
    });

    it("pide edad, grupo y coordinador al elegir un estudiante", async () => {
      const user = userEvent.setup();
      await abrirPestana(user);

      await user.selectOptions(screen.getByLabelText("Perfil"), "estudiante");
      await user.click(screen.getByRole("button", { name: "Crear persona y cuenta" }));

      expect(
        screen.getByText("La edad debe ser un número entero mayor que cero."),
      ).toBeInTheDocument();
      expect(screen.getByText("El grupo es obligatorio.")).toBeInTheDocument();
      expect(screen.getByText("Selecciona un coordinador.")).toBeInTheDocument();
      expect(mocks.crearPersonaConCuenta).not.toHaveBeenCalled();
    });

    it("crea un coordinador con su cuenta, avisa y abre su gestión", async () => {
      const user = userEvent.setup();
      mocks.crearPersonaConCuenta.mockResolvedValue({
        persona: {
          id: "p2",
          nombre: "Marta",
          perfil: { tipo: "coordinador", especialidad: "Mates" },
          activo: true,
        },
        cuenta: { id: "c2", usuario: "marta", personaId: "p2", activa: true },
      });
      mocks.obtenerCuenta.mockResolvedValue({
        id: "c2",
        usuario: "marta",
        personaId: "p2",
        activa: true,
        esAdministradora: false,
      });
      await abrirPestana(user);

      await user.type(screen.getByLabelText("Nombre"), "  Marta ");
      await user.selectOptions(screen.getByLabelText("Perfil"), "coordinador");
      await user.type(screen.getByLabelText("Especialidad"), "Mates");
      await user.type(screen.getByLabelText("Usuario"), "marta");
      await user.type(screen.getByLabelText("Contraseña inicial"), "Clave-12345");
      await user.click(screen.getByRole("button", { name: "Crear persona y cuenta" }));

      expect(mocks.crearPersonaConCuenta).toHaveBeenCalledWith({
        persona: { nombre: "Marta", perfil: { tipo: "coordinador", especialidad: "Mates" } },
        usuario: "marta",
        contrasena: "Clave-12345",
      });
      expect(await screen.findByText(/Cuenta «marta» creada correctamente/)).toBeInTheDocument();
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      await waitFor(() => expect(mocks.listarCuentas).toHaveBeenCalledTimes(2));
      expect(await screen.findByRole("heading", { name: "Gestionar cuenta" })).toBeInTheDocument();
      expect(mocks.obtenerCuenta.mock.calls[0][0]).toBe("c2");
    });

    it("muestra el error de la API, conserva lo escrito y vacía la contraseña", async () => {
      const user = userEvent.setup();
      mocks.crearPersonaConCuenta.mockRejectedValue(
        new ApiError(409, { status: 409, detail: "El usuario ya está en uso." }),
      );
      await abrirPestana(user);

      await user.type(screen.getByLabelText("Nombre"), "Marta");
      await user.selectOptions(screen.getByLabelText("Perfil"), "jefeDepartamento");
      await user.type(screen.getByLabelText("Usuario"), "marta");
      await user.type(screen.getByLabelText("Contraseña inicial"), "Clave-12345");
      await user.click(screen.getByRole("button", { name: "Crear persona y cuenta" }));

      expect(await screen.findByText("El usuario ya está en uso.")).toBeInTheDocument();
      expect(screen.getByLabelText("Contraseña inicial")).toHaveValue("");
      expect(screen.getByLabelText("Nombre")).toHaveValue("Marta");
    });
  });

  describe("gestionar una cuenta", () => {
    it("pide confirmación y desactiva la cuenta", async () => {
      const user = userEvent.setup();
      mocks.cambiarEstadoCuenta.mockResolvedValue(undefined);
      await abrirGestion(user);
      mocks.obtenerCuenta.mockResolvedValue({ ...cuentaLuis, activa: false });

      await user.click(screen.getByRole("button", { name: "Desactivar cuenta" }));
      expect(mocks.cambiarEstadoCuenta).not.toHaveBeenCalled();
      await user.click(screen.getByRole("button", { name: "Confirmar" }));

      expect(mocks.cambiarEstadoCuenta).toHaveBeenCalledWith("c1", false);
      expect(await screen.findByText(/Cuenta desactivada/)).toBeInTheDocument();
      expect(await screen.findByRole("button", { name: "Activar cuenta" })).toBeInTheDocument();
    });

    it("no cambia nada si se cancela la confirmación", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      await user.click(screen.getByRole("button", { name: "Desactivar cuenta" }));
      await user.click(screen.getByRole("button", { name: "Cancelar" }));

      expect(mocks.cambiarEstadoCuenta).not.toHaveBeenCalled();
      expect(screen.getByRole("button", { name: "Desactivar cuenta" })).toBeInTheDocument();
    });

    it("muestra el error de la API al cambiar el estado", async () => {
      const user = userEvent.setup();
      mocks.cambiarEstadoCuenta.mockRejectedValue(new ApiError(404));
      await abrirGestion(user);

      await user.click(screen.getByRole("button", { name: "Desactivar cuenta" }));
      await user.click(screen.getByRole("button", { name: "Confirmar" }));

      expect(await screen.findByText("El recurso solicitado no existe.")).toBeInTheDocument();
    });

    it("valida la nueva contraseña sin llamar a la API", async () => {
      const user = userEvent.setup();
      await abrirGestion(user);

      await user.click(screen.getByRole("button", { name: "Restablecer contraseña" }));

      expect(screen.getByText("La nueva contraseña es obligatoria.")).toBeInTheDocument();
      expect(mocks.restablecerContrasena).not.toHaveBeenCalled();
    });

    it("restablece la contraseña, avisa y vacía el campo", async () => {
      const user = userEvent.setup();
      mocks.restablecerContrasena.mockResolvedValue(undefined);
      await abrirGestion(user);

      const campo = screen.getByLabelText("Nueva contraseña");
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

      await user.type(screen.getByLabelText("Nueva contraseña"), "x");
      await user.click(screen.getByRole("button", { name: "Restablecer contraseña" }));

      expect(await screen.findByText("Contraseña no válida.")).toBeInTheDocument();
      expect(screen.getByLabelText("Nueva contraseña")).toHaveValue("");
    });
  });

  describe("permisos", () => {
    it.each(["coordinador", "estudiante", "jefeDepartamento"])(
      "al rol %s le muestra que la operación no está permitida",
      async (rol) => {
        mocks.obtenerSesion.mockResolvedValue({ ...administrador, rol });
        render(<CuentasPage />);

        expect(await screen.findByRole("alert")).toHaveTextContent(
          "La operación no está permitida.",
        );
        expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
        expect(mocks.listarCuentas).not.toHaveBeenCalled();
        expect(mocks.listarPersonas).not.toHaveBeenCalled();
      },
    );

    it("pide iniciar sesión cuando no hay sesión", async () => {
      mocks.obtenerSesion.mockRejectedValue(new ApiError(401));
      render(<CuentasPage />);

      expect(await screen.findByRole("alert")).toHaveTextContent("Inicia sesión de nuevo.");
      expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
    });

    it("muestra que se están comprobando los permisos", async () => {
      mocks.obtenerSesion.mockReturnValue(new Promise(() => {}));
      render(<CuentasPage />);

      expect(await screen.findByText("Comprobando permisos…")).toBeInTheDocument();
      expect(screen.queryByLabelText("Contraseña inicial")).not.toBeInTheDocument();
    });
  });
});
