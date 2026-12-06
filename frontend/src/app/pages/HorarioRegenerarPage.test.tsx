import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { HorarioRegenerarPage } from "./HorarioRegenerarPage";

const mocks = vi.hoisted(() => ({
  cargarCatalogos: vi.fn(),
  obtenerHorario: vi.fn(),
  listarBloques: vi.fn(),
  regenerarHorario: vi.fn(),
}));

vi.mock("../../api/catalogos", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/catalogos")>()),
  cargarCatalogos: mocks.cargarCatalogos,
}));
vi.mock("../../api/horarios", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/horarios")>()),
  obtenerHorario: mocks.obtenerHorario,
}));
vi.mock("../../api/bloques", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/bloques")>()),
  listarBloques: mocks.listarBloques,
}));
vi.mock("../../api/generacion", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/generacion")>()),
  regenerarHorario: mocks.regenerarHorario,
}));

const catalogos = {
  programas: [{ id: "p1", nombre: "Ingeniería Informática", planEstudio: "2024", activo: false }],
  asignaturas: [{ id: "a1", nombre: "Cálculo" }],
  coordinadores: [{ id: "c1", nombre: "Ana Pérez" }],
};

function clase(fecha: string, horaInicio: string, horaFin: string) {
  return {
    bloqueId: "b1",
    descripcion: "Derivadas",
    asignaturaId: "a1",
    tipoActividad: "teoria",
    nivelComplejidad: "medio",
    fecha,
    horaInicio,
    horaFin,
    periodoImp: "09-2026 - 01-2027",
    aulaId: "u1",
  };
}

const horario = {
  id: "h1",
  programaId: "p1",
  periodoAcademico: "09-2026 - 01-2027",
  coordinadorId: "c1",
  fechaInicioAutorizacion: "2026-09-01",
  fechaCreacion: "2026-09-02T14:30:00Z",
  estado: "generado",
  cantTotalBloques: 1,
  parametros: {
    cantidadImparticiones: 40,
    proporciones: { teoria: 50, practica: 40, laboratorio: 10 },
    coberturaMinima: 70,
    nivelComplejidad: "alto",
  },
  resumen: null,
  bloques: [
    clase("2026-09-07", "08:00", "09:30"),
    clase("2026-09-14", "08:00", "09:30"),
    clase("2026-09-09", "10:00", "11:30"),
  ],
};

const resultado = {
  ...horario,
  resumen: {
    imparticiones: 30,
    bloquesDistintos: 1,
    porTipo: { teoria: 15, practica: 12, laboratorio: 3 },
    complejidadPromedio: 2.7,
    nivelComplejidad: "alto",
    cobertura: [
      { asignaturaId: "a1", bloquesSeleccionados: 1, bloquesRequeridos: 1, bloquesUtilizados: 1 },
    ],
  },
};

function renderPagina() {
  return render(
    <MemoryRouter initialEntries={["/horarios/h1/regenerar"]}>
      <Routes>
        <Route path="/horarios/:horarioId/regenerar" element={<HorarioRegenerarPage />} />
        <Route path="/horarios/:horarioId" element={<p>Detalle del horario</p>} />
      </Routes>
    </MemoryRouter>,
  );
}

const enviar = () => screen.getByRole("button", { name: "Regenerar horario" });

describe("HorarioRegenerarPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.cargarCatalogos.mockResolvedValue(catalogos);
    mocks.obtenerHorario.mockResolvedValue(horario);
    mocks.listarBloques.mockResolvedValue({
      items: [
        {
          id: "b1",
          descripcion: "Derivadas",
          asignaturaId: "a1",
          tipoActividad: "teoria",
          nivelComplejidad: "medio",
          activo: true,
        },
      ],
      page: 1,
      pageSize: 100,
      totalItems: 1,
    });
  });

  it("carga el horario y rellena el programa, las franjas y los criterios actuales", async () => {
    renderPagina();

    expect(await screen.findByRole("form", { name: "Regenerar horario" })).toBeInTheDocument();
    expect(mocks.obtenerHorario.mock.calls[0][0]).toBe("h1");
    expect(screen.getByLabelText("Programa")).toHaveValue("p1");
    expect(screen.getByLabelText("Programa")).toBeDisabled();
    expect(screen.getByLabelText("Coordinador")).toHaveValue("c1");
    expect(screen.getByLabelText("Día de la franja 1")).toHaveValue("lunes");
    expect(screen.getByLabelText("Hora de inicio de la franja 1")).toHaveValue("08:00");
    expect(screen.getByLabelText("Día de la franja 2")).toHaveValue("miercoles");
    expect(screen.getByLabelText("Hora de fin de la franja 2")).toHaveValue("11:30");
    expect(screen.queryByLabelText("Día de la franja 3")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Cantidad de imparticiones")).toHaveValue(40);
    expect(screen.getByLabelText("Cobertura mínima (%)")).toHaveValue(70);
    expect(screen.getByLabelText("Teoría (%)")).toHaveValue(50);
    expect(screen.getByLabelText("Nivel de complejidad")).toHaveValue("alto");
    expect(screen.getByLabelText("Fecha de inicio")).toHaveValue("");
    expect(screen.getByRole("link", { name: "Cancelar" })).toHaveAttribute("href", "/horarios/h1");
    expect(screen.getByText(/no se conservan al generar/)).toBeInTheDocument();
  });

  it("pide de nuevo las fechas y los candidatos antes de enviar", async () => {
    const user = userEvent.setup();
    renderPagina();
    await screen.findByRole("form", { name: "Regenerar horario" });

    await user.click(enviar());

    expect(screen.getByText("La fecha de inicio es obligatoria.")).toBeInTheDocument();
    expect(screen.getByText("Selecciona al menos un bloque candidato.")).toBeInTheDocument();
    expect(mocks.regenerarHorario).not.toHaveBeenCalled();
  });

  it("regenera el mismo horario sin mandar el programa y muestra el resumen", async () => {
    const user = userEvent.setup();
    mocks.regenerarHorario.mockResolvedValue(resultado);
    renderPagina();
    await screen.findByRole("form", { name: "Regenerar horario" });

    await user.type(screen.getByLabelText("Fecha de inicio"), "2026-09-07");
    await user.type(screen.getByLabelText("Fecha de fin"), "2027-01-29");
    await user.click(await screen.findByLabelText("Incluir Derivadas"));
    await user.clear(screen.getByLabelText("Cantidad de imparticiones"));
    await user.type(screen.getByLabelText("Cantidad de imparticiones"), "30");
    await user.click(enviar());

    expect(mocks.regenerarHorario).toHaveBeenCalledWith("h1", {
      coordinadorId: "c1",
      fechaInicio: "2026-09-07",
      fechaFin: "2027-01-29",
      franjas: [
        { diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" },
        { diaSemana: "miercoles", horaInicio: "10:00", horaFin: "11:30" },
      ],
      bloqueIds: ["b1"],
      cantidadImparticiones: 30,
      proporciones: { teoria: 50, practica: 40, laboratorio: 10 },
      coberturaMinima: 70,
      nivelComplejidad: "alto",
    });
    expect(await screen.findByText("Horario regenerado correctamente.")).toBeInTheDocument();
    expect(screen.getByText("Alto (promedio 2,70)")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver horario por semanas" })).toHaveAttribute(
      "href",
      "/horarios/h1",
    );
  });

  it("informa de que el horario ya no está en GENERADO y conserva el formulario", async () => {
    const user = userEvent.setup();
    mocks.regenerarHorario.mockRejectedValue(
      new ApiError(409, { type: "generacion/estado-invalido", status: 409 }),
    );
    renderPagina();
    await screen.findByRole("form", { name: "Regenerar horario" });

    await user.type(screen.getByLabelText("Fecha de inicio"), "2026-09-07");
    await user.type(screen.getByLabelText("Fecha de fin"), "2027-01-29");
    await user.click(await screen.findByLabelText("Incluir Derivadas"));
    await user.click(enviar());

    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("Este horario ya no se puede regenerar");
    expect(alerta).toHaveTextContent("estado GENERADO");
    expect(screen.getByLabelText("Fecha de inicio")).toHaveValue("2026-09-07");
  });

  it("muestra el error cuando el horario no existe y permite reintentar", async () => {
    const user = userEvent.setup();
    mocks.obtenerHorario.mockRejectedValueOnce(new ApiError(404)).mockResolvedValueOnce(horario);
    renderPagina();

    expect(await screen.findByRole("alert")).toHaveTextContent("El recurso solicitado no existe.");
    await user.click(screen.getByRole("button", { name: "Reintentar" }));

    expect(await screen.findByRole("form", { name: "Regenerar horario" })).toBeInTheDocument();
  });
});
