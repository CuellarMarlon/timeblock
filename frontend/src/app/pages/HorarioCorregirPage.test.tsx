import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { HorarioCorregirPage } from "./HorarioCorregirPage";

const mocks = vi.hoisted(() => ({
  horario: vi.fn(),
  catalogos: vi.fn(),
  bloques: vi.fn(),
  corregir: vi.fn(),
  sesion: vi.fn(),
}));
vi.mock("../../api/horarios", () => ({ obtenerHorario: mocks.horario }));
vi.mock("../../api/catalogos", async (original) => ({
  ...(await original<typeof import("../../api/catalogos")>()),
  cargarCatalogos: mocks.catalogos,
}));
vi.mock("../../api/bloques", async (original) => ({
  ...(await original<typeof import("../../api/bloques")>()),
  listarBloques: mocks.bloques,
}));
vi.mock("../../api/generacion", () => ({ corregirHorario: mocks.corregir }));
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));

const horario = {
  id: "h1",
  programaId: "p1",
  coordinadorId: "c1",
  estado: "generado",
  bloques: [
    {
      bloqueId: "b1",
      descripcion: "Conjuntos",
      asignaturaId: "a1",
      fecha: "2026-09-07",
      horaInicio: "08:00:00",
      horaFin: "09:30:00",
      aulaId: "u1",
    },
    {
      bloqueId: "b2",
      descripcion: "Funciones",
      asignaturaId: "a1",
      fecha: "2026-09-14",
      horaInicio: "08:00:00",
      horaFin: "09:30:00",
      aulaId: "u1",
    },
  ],
};

function renderPagina() {
  return render(
    <MemoryRouter initialEntries={["/horarios/h1/corregir"]}>
      <Routes>
        <Route path="/horarios/:horarioId/corregir" element={<HorarioCorregirPage />} />
        <Route path="/horarios/:horarioId" element={<p>Detalle actualizado</p>} />
      </Routes>
    </MemoryRouter>,
  );
}

describe("HorarioCorregirPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.horario.mockResolvedValue(horario);
    mocks.catalogos.mockResolvedValue({
      programas: [],
      coordinadores: [],
      asignaturas: [{ id: "a1", nombre: "Matemática" }],
    });
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { rol: "coordinador", personaId: "c1" },
    });
    mocks.bloques.mockImplementation((_filtros, paginacion) =>
      Promise.resolve({
        items:
          paginacion.page === 1
            ? [{ id: "b1", descripcion: "Conjuntos", asignaturaId: "a1", activo: true }]
            : [
                { id: "b2", descripcion: "Funciones", asignaturaId: "a1", activo: true },
                { id: "b3", descripcion: "Otro programa", asignaturaId: "a2", activo: true },
              ],
        page: paginacion.page,
        pageSize: 100,
        totalItems: 101,
      }),
    );
  });

  it("carga todas las páginas y guarda las clases modificadas en un solo envío", async () => {
    const user = userEvent.setup();
    mocks.corregir.mockResolvedValue(horario);
    renderPagina();
    const primero = await screen.findByLabelText("Bloque de la clase 1");
    expect(screen.getAllByText("Matemática")).toHaveLength(2);
    expect(screen.queryByRole("option", { name: "Otro programa" })).not.toBeInTheDocument();
    await user.selectOptions(primero, "b2");
    await user.selectOptions(screen.getByLabelText("Bloque de la clase 2"), "b1");
    await user.click(screen.getByRole("button", { name: "Guardar cambios" }));
    expect(mocks.corregir).toHaveBeenCalledWith("h1", [
      {
        bloqueId: "b2",
        fecha: "2026-09-07",
        horaInicio: "08:00:00",
        horaFin: "09:30:00",
        aulaId: "u1",
      },
      {
        bloqueId: "b1",
        fecha: "2026-09-14",
        horaInicio: "08:00:00",
        horaFin: "09:30:00",
        aulaId: "u1",
      },
    ]);
    expect(await screen.findByText("Detalle actualizado")).toBeInTheDocument();
    expect(mocks.bloques).toHaveBeenCalledTimes(2);
  });

  it("conserva los cambios si la API rechaza la corrección", async () => {
    const user = userEvent.setup();
    mocks.corregir.mockRejectedValue(new ApiError(409, { detail: "El horario cambió." }));
    renderPagina();
    await user.selectOptions(await screen.findByLabelText("Bloque de la clase 1"), "b2");
    await user.click(screen.getByRole("button", { name: "Guardar cambios" }));
    expect(await screen.findByText("El horario cambió.")).toBeInTheDocument();
    expect(screen.getByLabelText("Bloque de la clase 1")).toHaveValue("b2");
  });

  it("no ofrece edición a quien no creó el horario", async () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { rol: "coordinador", personaId: "otra" },
    });
    renderPagina();
    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Guardar cambios" })).not.toBeInTheDocument();
  });
});
