import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { HorarioDetallePage } from "./HorarioDetallePage";

const mocks = vi.hoisted(() => ({
  cargarCatalogos: vi.fn(),
  obtenerHorario: vi.fn(),
  listarAulas: vi.fn(),
  sesion: vi.fn(),
}));

vi.mock("../../api/aulas", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/aulas")>()),
  listarAulas: mocks.listarAulas,
}));

vi.mock("../../api/catalogos", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/catalogos")>()),
  cargarCatalogos: mocks.cargarCatalogos,
}));
vi.mock("../../api/horarios", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/horarios")>()),
  obtenerHorario: mocks.obtenerHorario,
}));
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));

const catalogos = {
  programas: [{ id: "p1", nombre: "Ingeniería Informática", planEstudio: "2024" }],
  asignaturas: [{ id: "a1", nombre: "Cálculo" }],
  coordinadores: [{ id: "c1", nombre: "Ana Pérez" }],
};

const bloqueEnHorario = {
  bloqueId: "b1",
  descripcion: "Derivadas",
  asignaturaId: "a1",
  tipoActividad: "teoria",
  nivelComplejidad: "medio",
  horaInicio: null,
  horaFin: null,
  periodoImp: null,
  aulaId: null,
};

const horario = {
  id: "h1",
  programaId: "p1",
  periodoAcademico: "2026-2027",
  coordinadorId: "c1",
  fechaInicioAutorizacion: "2026-09-01",
  fechaCreacion: "2026-10-01T12:00:00Z",
  estado: "generado",
  cantTotalBloques: 1,
  // Un mismo bloque puede salir en varias fechas
  bloques: [
    { ...bloqueEnHorario, fecha: "2026-11-20" },
    { ...bloqueEnHorario, fecha: "2026-11-27" },
  ],
};

function renderPagina(aviso?: string) {
  return render(
    <MemoryRouter initialEntries={[{ pathname: "/horarios/h1", state: aviso ? { aviso } : null }]}>
      <Routes>
        <Route path="/horarios/:horarioId" element={<HorarioDetallePage />} />
      </Routes>
    </MemoryRouter>,
  );
}

describe("HorarioDetallePage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.cargarCatalogos.mockResolvedValue(catalogos);
    mocks.obtenerHorario.mockResolvedValue(horario);
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { rol: "coordinador", personaId: "c1" },
    });
    mocks.listarAulas.mockResolvedValue({
      items: [{ id: "u1", edificio: "Edificio A", capacidad: 30 }],
      page: 1,
      pageSize: 100,
      totalItems: 1,
    });
  });

  it("muestra los datos del horario, su estado GENERADO y cada bloque con su fecha", async () => {
    renderPagina();

    expect(screen.getByText("Cargando horario…")).toBeInTheDocument();
    expect(await screen.findByText("GENERADO")).toBeInTheDocument();
    expect(screen.getByText("2026-2027")).toBeInTheDocument();
    expect(screen.getByText("Ingeniería Informática")).toBeInTheDocument();
    expect(screen.getByText("Ana Pérez")).toBeInTheDocument();

    expect(screen.getByRole("row", { name: /2026-11-20/ })).toHaveTextContent("Derivadas");
    expect(screen.getByRole("row", { name: /2026-11-27/ })).toHaveTextContent("Cálculo");
    expect(screen.getAllByRole("link", { name: "Derivadas" })).toHaveLength(2);
  });

  it("no ofrece corrección ni regeneración a otro coordinador", async () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { rol: "coordinador", personaId: "otro" },
    });
    renderPagina();
    await screen.findByText("GENERADO");
    expect(screen.queryByRole("link", { name: "Corregir horario" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Regenerar horario" })).not.toBeInTheDocument();
  });

  it("muestra el aviso de éxito tras crear el horario", async () => {
    renderPagina("Horario creado correctamente con estado GENERADO.");

    expect(
      await screen.findByText("Horario creado correctamente con estado GENERADO."),
    ).toBeInTheDocument();
  });

  it("indica cuando el horario no tiene bloques", async () => {
    mocks.obtenerHorario.mockResolvedValue({ ...horario, cantTotalBloques: 0, bloques: [] });
    renderPagina();

    expect(await screen.findByText("Este horario no tiene bloques asociados.")).toBeInTheDocument();
  });

  it("muestra el error cuando el horario no existe", async () => {
    mocks.obtenerHorario.mockRejectedValue(
      new ApiError(404, { title: "No encontrado", detail: "El horario no existe.", status: 404 }),
    );
    renderPagina();

    expect(await screen.findByText("El horario no existe.")).toBeInTheDocument();
  });
  describe("con un horario generado", () => {
    const programado = {
      ...horario,
      periodoAcademico: "09-2026 - 01-2027",
      cantTotalBloques: 1,
      parametros: {
        cantidadImparticiones: 2,
        proporciones: { teoria: 100, practica: 0, laboratorio: 0 },
        coberturaMinima: 100,
        nivelComplejidad: "medio",
      },
      resumen: {
        imparticiones: 2,
        bloquesDistintos: 1,
        porTipo: { teoria: 2, practica: 0, laboratorio: 0 },
        complejidadPromedio: 2,
        nivelComplejidad: "medio",
        cobertura: null,
      },
      bloques: [
        {
          ...bloqueEnHorario,
          fecha: "2026-09-07",
          horaInicio: "08:00",
          horaFin: "09:30",
          periodoImp: "09-2026 - 01-2027",
          aulaId: "u1",
        },
        {
          ...bloqueEnHorario,
          fecha: "2026-09-14",
          horaInicio: "08:00",
          horaFin: "09:30",
          periodoImp: "09-2026 - 01-2027",
          aulaId: "u1",
        },
      ],
    };

    it("muestra el resumen, la vista por semanas y el enlace para regenerar", async () => {
      mocks.obtenerHorario.mockResolvedValue(programado);
      renderPagina();

      expect(
        await screen.findByRole("heading", { name: "Horario por semanas" }),
      ).toBeInTheDocument();
      expect(screen.getByRole("heading", { name: "Resumen del horario" })).toBeInTheDocument();
      expect(screen.getByText(/solo se calcula al generar el horario/)).toBeInTheDocument();
      expect(screen.getByText("09-2026 - 01-2027", { selector: "strong" })).toBeInTheDocument();
      expect(
        await screen.findByRole("row", { name: /Lunes 7.*Cálculo.*Edificio A/ }),
      ).toBeInTheDocument();
      expect(screen.queryByRole("heading", { name: "Bloques y fechas" })).not.toBeInTheDocument();
      expect(screen.getByRole("link", { name: "Regenerar horario" })).toHaveAttribute(
        "href",
        "/horarios/h1/regenerar",
      );
    });

    it("sigue mostrando las clases si las aulas no se pueden cargar", async () => {
      mocks.obtenerHorario.mockResolvedValue(programado);
      mocks.listarAulas.mockRejectedValue(new ApiError(500));
      renderPagina();

      expect(await screen.findByRole("alert")).toBeInTheDocument();
      expect(screen.getByRole("row", { name: /Lunes 7.*Aula no disponible/ })).toBeInTheDocument();
    });

    it("no consulta las aulas en los horarios de M4 sin hora", async () => {
      renderPagina();

      expect(await screen.findByRole("heading", { name: "Bloques y fechas" })).toBeInTheDocument();
      expect(
        screen.queryByRole("heading", { name: "Resumen del horario" }),
      ).not.toBeInTheDocument();
      expect(mocks.listarAulas).not.toHaveBeenCalled();
    });
  });
});
