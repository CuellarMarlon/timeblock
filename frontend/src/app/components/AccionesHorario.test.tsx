import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ApiError } from "../../api/errors";
import type { EstadoHorario, Horario } from "../../api/horarios";
import type { Rol, Sesion } from "../../api/sesion";
import { AccionesHorario } from "./AccionesHorario";

const mocks = vi.hoisted(() => ({
  enviarAValidacion: vi.fn(),
  devolverACorreccion: vi.fn(),
  cancelarHorario: vi.fn(),
  validarHorario: vi.fn(),
  revisarHorario: vi.fn(),
}));

vi.mock("../../api/horarios", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/horarios")>()),
  enviarAValidacion: mocks.enviarAValidacion,
  devolverACorreccion: mocks.devolverACorreccion,
  cancelarHorario: mocks.cancelarHorario,
  validarHorario: mocks.validarHorario,
}));

vi.mock("../../api/revisiones", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/revisiones")>()),
  revisarHorario: mocks.revisarHorario,
}));

function horario(estado: EstadoHorario): Horario {
  return {
    id: "h1",
    programaId: "p1",
    periodoAcademico: "2026-2027",
    coordinadorId: "c1",
    fechaInicioAutorizacion: "2026-09-01",
    fechaCreacion: "2026-10-01T12:00:00Z",
    estado,
    cantTotalBloques: 1,
    bloques: [],
  };
}

function sesion(rol: Rol, personaId: string | null = "c1"): Sesion {
  return { cuentaId: "s1", usuario: "usuario", rol, personaId, nombre: null };
}

type Usuario = ReturnType<typeof userEvent.setup>;

function renderAcciones(estado: EstadoHorario, s: Sesion, onHecho = vi.fn()) {
  render(<AccionesHorario horario={horario(estado)} sesion={s} onHecho={onHecho} />);
  return onHecho;
}

async function abrir(user: Usuario, nombre: string) {
  await user.click(screen.getByRole("button", { name: nombre }));
  return within(screen.getByRole("dialog"));
}

describe("AccionesHorario", () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  describe("qué acciones se ofrecen", () => {
    it("al creador le ofrece enviar y cancelar un horario generado", () => {
      renderAcciones("generado", sesion("coordinador"));

      expect(screen.getByRole("button", { name: "Enviar a validación" })).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Cancelar horario" })).toBeInTheDocument();
      expect(screen.queryByRole("button", { name: "Validar horario" })).not.toBeInTheDocument();
    });

    it("al creador le ofrece devolver, cancelar y validar uno pendiente", () => {
      renderAcciones("pendienteValidacion", sesion("coordinador"));

      expect(screen.getByRole("button", { name: "Devolver a corrección" })).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Cancelar horario" })).toBeInTheDocument();
      expect(screen.getByRole("button", { name: "Validar horario" })).toBeInTheDocument();
    });

    it("a otro coordinador solo le ofrece validar uno pendiente", () => {
      renderAcciones("pendienteValidacion", sesion("coordinador", "otro"));

      expect(screen.getByRole("button", { name: "Validar horario" })).toBeInTheDocument();
      expect(
        screen.queryByRole("button", { name: "Devolver a corrección" }),
      ).not.toBeInTheDocument();
      expect(screen.queryByRole("button", { name: "Cancelar horario" })).not.toBeInTheDocument();
    });

    it("al jefe le ofrece revisar solo un horario en revisión", () => {
      renderAcciones("enRevision", sesion("jefeDepartamento", "j1"));

      expect(screen.getByRole("button", { name: "Revisar horario" })).toBeInTheDocument();
    });

    it.each(["estudiante", "administrador"] as Rol[])("al rol %s no le ofrece nada", (rol) => {
      renderAcciones("pendienteValidacion", sesion(rol, null));

      expect(screen.queryByRole("button")).not.toBeInTheDocument();
    });

    it.each(["validado", "aprobado", "rechazado", "cancelado"] as EstadoHorario[])(
      "no ofrece acciones a un coordinador en el estado %s",
      (estado) => {
        renderAcciones(estado, sesion("coordinador"));

        expect(screen.queryByRole("button")).not.toBeInTheDocument();
      },
    );
  });

  describe("enviar, devolver y cancelar", () => {
    it("envía a validación y avisa", async () => {
      const user = userEvent.setup();
      mocks.enviarAValidacion.mockResolvedValue(undefined);
      const onHecho = renderAcciones("generado", sesion("coordinador"));

      await user.click(screen.getByRole("button", { name: "Enviar a validación" }));

      expect(mocks.enviarAValidacion).toHaveBeenCalledWith("h1");
      expect(onHecho).toHaveBeenCalledWith("Horario enviado a validación.");
    });

    it("muestra el error de la API al enviar (403) y no avisa", async () => {
      const user = userEvent.setup();
      mocks.enviarAValidacion.mockRejectedValue(new ApiError(403));
      const onHecho = renderAcciones("generado", sesion("coordinador"));

      await user.click(screen.getByRole("button", { name: "Enviar a validación" }));

      expect(await screen.findByRole("alert")).toHaveTextContent("La operación no está permitida.");
      expect(onHecho).not.toHaveBeenCalled();
    });

    it("muestra el conflicto de estado de la API (409)", async () => {
      const user = userEvent.setup();
      mocks.enviarAValidacion.mockRejectedValue(
        new ApiError(409, { status: 409, detail: "El horario no está completo." }),
      );
      renderAcciones("generado", sesion("coordinador"));

      await user.click(screen.getByRole("button", { name: "Enviar a validación" }));

      expect(await screen.findByText("El horario no está completo.")).toBeInTheDocument();
    });

    it("devuelve a corrección y avisa", async () => {
      const user = userEvent.setup();
      mocks.devolverACorreccion.mockResolvedValue(undefined);
      const onHecho = renderAcciones("pendienteValidacion", sesion("coordinador"));

      await user.click(screen.getByRole("button", { name: "Devolver a corrección" }));

      expect(mocks.devolverACorreccion).toHaveBeenCalledWith("h1");
      expect(onHecho).toHaveBeenCalledWith("Horario devuelto a corrección.");
    });

    it("pide confirmación antes de cancelar", async () => {
      const user = userEvent.setup();
      mocks.cancelarHorario.mockResolvedValue(undefined);
      const onHecho = renderAcciones("generado", sesion("coordinador"));

      const dialogo = await abrir(user, "Cancelar horario");
      expect(mocks.cancelarHorario).not.toHaveBeenCalled();
      await user.click(dialogo.getByRole("button", { name: "Sí, cancelar horario" }));

      expect(mocks.cancelarHorario).toHaveBeenCalledWith("h1");
      expect(onHecho).toHaveBeenCalledWith("Horario cancelado.");
    });

    it("no cancela si se elige volver", async () => {
      const user = userEvent.setup();
      renderAcciones("generado", sesion("coordinador"));

      const dialogo = await abrir(user, "Cancelar horario");
      await user.click(dialogo.getByRole("button", { name: "No, volver" }));

      expect(mocks.cancelarHorario).not.toHaveBeenCalled();
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });
  });

  describe("validar", () => {
    it("valida sin observaciones enviando null", async () => {
      const user = userEvent.setup();
      mocks.validarHorario.mockResolvedValue({});
      const onHecho = renderAcciones("pendienteValidacion", sesion("coordinador", "otro"));

      const dialogo = await abrir(user, "Validar horario");
      await user.click(dialogo.getByRole("button", { name: "Validar horario" }));

      expect(mocks.validarHorario).toHaveBeenCalledWith("h1", null);
      expect(onHecho).toHaveBeenCalledWith(
        "Horario validado. Pasa a revisión del jefe de departamento.",
      );
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    });

    it("envía las observaciones sin espacios sobrantes", async () => {
      const user = userEvent.setup();
      mocks.validarHorario.mockResolvedValue({});
      renderAcciones("pendienteValidacion", sesion("coordinador", "otro"));

      const dialogo = await abrir(user, "Validar horario");
      await user.type(dialogo.getByLabelText("Observaciones (opcional)"), "  Todo correcto ");
      await user.click(dialogo.getByRole("button", { name: "Validar horario" }));

      expect(mocks.validarHorario).toHaveBeenCalledWith("h1", "Todo correcto");
    });

    it("muestra el 403 de la API y mantiene el diálogo abierto", async () => {
      const user = userEvent.setup();
      mocks.validarHorario.mockRejectedValue(new ApiError(403));
      const onHecho = renderAcciones("pendienteValidacion", sesion("coordinador", "otro"));

      const dialogo = await abrir(user, "Validar horario");
      await user.click(dialogo.getByRole("button", { name: "Validar horario" }));

      expect(await dialogo.findByRole("alert")).toHaveTextContent(
        "La operación no está permitida.",
      );
      expect(onHecho).not.toHaveBeenCalled();
    });
  });

  describe("revisar", () => {
    it("exige elegir una decisión", async () => {
      const user = userEvent.setup();
      renderAcciones("enRevision", sesion("jefeDepartamento", "j1"));

      const dialogo = await abrir(user, "Revisar horario");
      await user.click(dialogo.getByRole("button", { name: "Registrar revisión" }));

      expect(dialogo.getByText("Selecciona una decisión.")).toBeInTheDocument();
      expect(mocks.revisarHorario).not.toHaveBeenCalled();
    });

    it("aprueba sin enviar criterios", async () => {
      const user = userEvent.setup();
      mocks.revisarHorario.mockResolvedValue({});
      const onHecho = renderAcciones("enRevision", sesion("jefeDepartamento", "j1"));

      const dialogo = await abrir(user, "Revisar horario");
      await user.selectOptions(dialogo.getByLabelText("Decisión"), "aprobado");
      await user.click(dialogo.getByRole("button", { name: "Registrar revisión" }));

      expect(mocks.revisarHorario).toHaveBeenCalledWith("h1", { decision: "aprobado" });
      expect(onHecho).toHaveBeenCalledWith("Horario aprobado.");
    });

    it("exige criterios al solicitar una nueva generación", async () => {
      const user = userEvent.setup();
      renderAcciones("enRevision", sesion("jefeDepartamento", "j1"));

      const dialogo = await abrir(user, "Revisar horario");
      await user.selectOptions(dialogo.getByLabelText("Decisión"), "solicitarNuevaGeneracion");
      await user.click(dialogo.getByRole("button", { name: "Registrar revisión" }));

      expect(dialogo.getByText("Indica los criterios de la nueva generación.")).toBeInTheDocument();
      expect(mocks.revisarHorario).not.toHaveBeenCalled();
    });

    it("solicita una nueva generación con observaciones y criterios", async () => {
      const user = userEvent.setup();
      mocks.revisarHorario.mockResolvedValue({});
      const onHecho = renderAcciones("enRevision", sesion("jefeDepartamento", "j1"));

      const dialogo = await abrir(user, "Revisar horario");
      await user.selectOptions(dialogo.getByLabelText("Decisión"), "solicitarNuevaGeneracion");
      await user.type(dialogo.getByLabelText("Observaciones (opcional)"), "Mucha teoría");
      await user.type(
        dialogo.getByLabelText("Criterios para la nueva generación"),
        "Subir la práctica",
      );
      await user.click(dialogo.getByRole("button", { name: "Registrar revisión" }));

      expect(mocks.revisarHorario).toHaveBeenCalledWith("h1", {
        decision: "solicitarNuevaGeneracion",
        observaciones: "Mucha teoría",
        criteriosNuevaGeneracion: "Subir la práctica",
      });
      expect(onHecho).toHaveBeenCalledWith("Se solicitó una nueva generación del horario.");
    });

    it("muestra el 409 de la API si otro jefe ya decidió", async () => {
      const user = userEvent.setup();
      mocks.revisarHorario.mockRejectedValue(
        new ApiError(409, { status: 409, detail: "El horario ya fue revisado." }),
      );
      renderAcciones("enRevision", sesion("jefeDepartamento", "j1"));

      const dialogo = await abrir(user, "Revisar horario");
      await user.selectOptions(dialogo.getByLabelText("Decisión"), "aprobado");
      await user.click(dialogo.getByRole("button", { name: "Registrar revisión" }));

      expect(await dialogo.findByText("El horario ya fue revisado.")).toBeInTheDocument();
    });
  });
});
