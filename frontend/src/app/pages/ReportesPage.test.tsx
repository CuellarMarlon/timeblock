import { describe, expect, it, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import {
  listarReporte,
  obtenerGraficosReporte,
  obtenerReporteAsistencia,
} from "../../api/reportes";
import { ReportesPage } from "./ReportesPage";

const mocks = vi.hoisted(() => ({
  listar: vi.fn(),
  graficos: vi.fn(),
  asistencia: vi.fn(),
  sesion: vi.fn(),
}));
vi.mock("../../api/reportes", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../../api/reportes")>();
  return {
    ...actual,
    listarReporte: mocks.listar,
    obtenerGraficosReporte: mocks.graficos,
    obtenerReporteAsistencia: mocks.asistencia,
  };
});
vi.mock("../useSesionActual", () => ({ useSesionActual: mocks.sesion }));
vi.mock("../../api/persons", () => ({
  listarPersonas: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, totalItems: 0 })),
}));
vi.mock("../../api/program", () => ({
  listarAsignaturas: vi.fn(async () => ({ items: [], page: 1, pageSize: 20, totalItems: 0 })),
}));
vi.mock("../../api/horarios", () => ({
  listarHorarios: vi.fn(async () => ({
    items: [{ id: "h1", periodoAcademico: "2026-2027", estado: "validado" }],
    page: 1,
    pageSize: 20,
    totalItems: 1,
  })),
}));
vi.mock("./matriculaBusquedas", () => ({
  buscarProgramas: vi.fn(async () => ({
    items: [
      { id: "p-1", nombre: "Programa uno" },
      { id: "p-2", nombre: "Programa dos" },
      { id: "p-3", nombre: "Programa tres" },
      { id: "p1", nombre: "Medicina" },
      { id: "p2", nombre: "Enfermería" },
    ],
    page: 1,
    pageSize: 20,
    totalItems: 5,
  })),
}));

async function seleccionarPrograma(user: ReturnType<typeof userEvent.setup>, id: string) {
  await screen.findByRole("option", { name: "Programa uno" });
  await user.selectOptions(screen.getByRole("combobox", { name: "Programa" }), id);
}

async function agregarPrograma(user: ReturnType<typeof userEvent.setup>, id: string) {
  await screen.findByRole("option", { name: "Programa uno" });
  await user.selectOptions(
    screen.getByRole("combobox", { name: "Añadir programa a la comparación" }),
    id,
  );
}

function renderPage() {
  mocks.sesion.mockReturnValue({
    status: "success",
    data: { rol: "coordinador", personaId: "c1", nombre: "Ana" },
  });
  mocks.listar.mockResolvedValue({
    items: [{ horarioId: "h1", programaNombre: "Medicina", estado: "validado" }],
    page: 1,
    pageSize: 20,
    totalItems: 1,
  });
  mocks.graficos.mockResolvedValue({
    graficos: [
      {
        id: "horariosPorEstado",
        titulo: "Horarios por estado",
        tipo: "barras",
        ejeX: "Estado",
        ejeY: "Cantidad",
        series: [
          {
            nombre: "Horarios",
            puntos: [
              { clave: "validado", etiqueta: "Validados", valor: 4 },
              { clave: "pendiente", etiqueta: "Pendientes", valor: null },
            ],
          },
        ],
      },
    ],
  });
  mocks.asistencia.mockResolvedValue({
    desempenoHorarios: [
      {
        programaId: "p1",
        programaNombre: "Medicina",
        horarioId: "h1",
        periodoAcademico: "2026-2027",
        porComplejidad: [
          {
            nivel: "alto",
            imparticiones: 1,
            estudiantesEvaluados: 2,
            presentes: 0,
            ausentes: 1,
            tardanzas: 0,
            justificadas: 0,
            sinRegistro: 1,
            tasaAsistencia: null,
            tasaInasistencia: 100,
          },
          {
            nivel: "bajo",
            imparticiones: 1,
            estudiantesEvaluados: 2,
            presentes: 1,
            ausentes: 0,
            tardanzas: 1,
            justificadas: 0,
            sinRegistro: 1,
            tasaAsistencia: 100,
            tasaInasistencia: 0,
          },
        ],
      },
    ],
    correlaciones: [
      {
        programaId: "p1",
        programaNombre: "Medicina",
        periodoAcademico: "2026-2027",
        imparticionesEvaluadas: 1,
        estudiantesEvaluados: 2,
        correlacionPearson: null,
        porComplejidad: [],
      },
    ],
    diezBloquesMayorInasistencia: [
      {
        programaId: "p1",
        programaNombre: "Medicina",
        periodoAcademico: "2026-2027",
        bloqueId: "b1",
        descripcion: "Anatomía",
        nivelComplejidad: "alto",
        creadorId: "c1",
        creadorNombre: "Ana",
        imparticiones: 1,
        estudiantesEvaluados: 2,
        presentes: 0,
        ausentes: 1,
        tardanzas: 0,
        justificadas: 0,
        sinRegistro: 1,
        tasaInasistencia: 100,
      },
    ],
    comparacionSolicitantes: [
      {
        programaId: "p1",
        programaNombre: "Medicina",
        periodoAcademico: "2026-2027",
        grupo: "1A",
        solicitantes: 1,
        registrosSolicitantes: 1,
        tasaSolicitantes: 100,
        registrosGrupo: 3,
        tasaGrupo: 50,
        diferenciaPuntosPorcentuales: 50,
      },
    ],
  });
  return render(
    <MemoryRouter>
      <ReportesPage />
    </MemoryRouter>,
  );
}

describe("ReportesPage", () => {
  it("distingue la preconsulta de un resultado vacío y reinicia el estado al cambiar de reporte", async () => {
    const user = userEvent.setup();
    renderPage();
    mocks.listar.mockResolvedValue({ items: [], page: 1, pageSize: 20, totalItems: 0 });
    mocks.graficos.mockResolvedValue({ graficos: [] });
    expect(
      screen.getByText("Aplica los filtros para consultar los resultados."),
    ).toBeInTheDocument();
    expect(
      screen.queryByText("No hay resultados para los filtros seleccionados."),
    ).not.toBeInTheDocument();
    await seleccionarPrograma(user, "p-1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(
      await screen.findByText("No hay resultados para los filtros seleccionados."),
    ).toBeInTheDocument();
    expect(
      await screen.findByText("No hay indicadores gráficos para este reporte."),
    ).toBeInTheDocument();
    await user.click(screen.getByRole("tab", { name: /Bloques más impartidos/ }));
    expect(
      screen.getByText("Aplica los filtros para consultar los resultados."),
    ).toBeInTheDocument();
  });

  it("avisa del límite gráfico solo cuando hay más de 20 puntos y conserva todas las filas", async () => {
    const user = userEvent.setup();
    renderPage();
    const nivel = {
      imparticiones: 1,
      estudiantesEvaluados: 1,
      presentes: 1,
      ausentes: 0,
      tardanzas: 0,
      justificadas: 0,
      sinRegistro: 0,
      tasaAsistencia: 100,
      tasaInasistencia: 0,
    };
    mocks.asistencia.mockResolvedValue({
      desempenoHorarios: [
        {
          horarioId: "h1",
          programaNombre: "Medicina",
          periodoAcademico: "2026",
          porComplejidad: Array.from({ length: 21 }, (_, i) => ({
            ...nivel,
            nivel: `nivel ${i + 1}`,
          })),
        },
      ],
      correlaciones: [],
      diezBloquesMayorInasistencia: [],
      comparacionSolicitantes: [],
    });
    await user.click(screen.getByRole("tab", { name: /Asistencia y desempeño/ }));
    await seleccionarPrograma(user, "p1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(await screen.findByText(/primeros 20 de 21 puntos/)).toBeInTheDocument();
    const tabla = screen.getByRole("table", { name: "Desempeño por horario y complejidad" });
    expect(within(tabla).getAllByRole("row")).toHaveLength(22);
    expect(within(tabla).getByText("nivel 21")).toBeInTheDocument();
  });
  it("espera el programa antes de consultar y presenta el reporte", async () => {
    const user = userEvent.setup();
    mocks.listar.mockClear();
    renderPage();
    expect(listarReporte).not.toHaveBeenCalled();
    await seleccionarPrograma(user, "p-1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(await screen.findByRole("cell", { name: "Medicina" })).toBeInTheDocument();
    expect(listarReporte).toHaveBeenCalledWith(
      "horarios-generados",
      expect.objectContaining({ programaId: "p-1", page: 1, pageSize: 20 }),
      expect.any(AbortSignal),
    );
  });

  it("permite cambiar de reporte y aplicar filtros", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Bloques más impartidos/ }));
    await seleccionarPrograma(user, "p-2");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "bloques-mas-impartidos",
        expect.objectContaining({ programaId: "p-2", limite: 10, page: 1 }),
        expect.any(AbortSignal),
      ),
    );
  });

  it("oculta los reportes a perfiles sin permiso", () => {
    mocks.sesion.mockReturnValue({
      status: "success",
      data: { rol: "estudiante", personaId: "e1", nombre: "Luis" },
    });
    render(
      <MemoryRouter>
        <ReportesPage />
      </MemoryRouter>,
    );
    expect(
      screen.getByText("Tu perfil no tiene acceso a los reportes académicos."),
    ).toBeInTheDocument();
  });

  it("exige coordinador para validados y envía varios programas en comparación", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Horarios validados/ }));
    expect(screen.getByLabelText("Coordinador")).toBeRequired();
    await user.click(screen.getByRole("tab", { name: /Comparación de programas/ }));
    await agregarPrograma(user, "p1");
    await agregarPrograma(user, "p2");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "comparacion-programas",
        expect.objectContaining({ programaIds: ["p1", "p2"] }),
        expect.any(AbortSignal),
      ),
    );
  });

  it("presenta distribuciones anidadas del comparativo en tablas ordenables", async () => {
    const user = userEvent.setup();
    renderPage();
    mocks.listar.mockResolvedValueOnce({
      items: [
        {
          programaId: "p1",
          programaNombre: "Medicina",
          horariosConsiderados: 1,
          imparticiones: 4,
          porAsignatura: [
            {
              asignaturaId: "a1",
              asignaturaNombre: "Biología",
              imparticiones: 3,
              bloquesDistintos: 2,
            },
            {
              asignaturaId: "a2",
              asignaturaNombre: "Anatomía",
              imparticiones: 1,
              bloquesDistintos: 1,
            },
          ],
          porComplejidad: [{ nivelComplejidad: "bajo", imparticiones: 4 }],
          porTipo: { teoria: 4, practica: 0, laboratorio: 0 },
          proporciones: { teoria: 100, practica: 0, laboratorio: 0 },
          complejidadPromedio: 1,
          nivelComplejidad: "bajo",
          equilibrio: { horariosEnEquilibrio: 1, equilibrado: true },
        },
      ],
      page: 1,
      pageSize: 1,
      totalItems: 1,
    });
    await user.click(screen.getByRole("tab", { name: /Comparación de programas/ }));
    await agregarPrograma(user, "p1");
    await agregarPrograma(user, "p2");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    const tabla = await screen.findByRole("table", { name: "Por asignatura · Medicina" });
    await user.click(within(tabla).getByRole("button", { name: /Imparticiones/ }));
    const filas = within(tabla).getAllByRole("row");
    expect(filas[1]).toHaveTextContent("Anatomía");
    expect(filas[2]).toHaveTextContent("Biología");
    expect(screen.getByRole("table", { name: "Por complejidad · Medicina" })).toHaveTextContent(
      "bajo",
    );
  });

  it("rechaza comparaciones con un único programa sin llamar la API ni exportar página parcial", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Comparación de programas/ }));
    await agregarPrograma(user, "p1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("al menos dos programas distintos");
    expect(listarReporte).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: "Exportar página actual" })).toBeDisabled();
  });

  it("evita duplicados y permite quitar programas de la comparación", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Comparación de programas/ }));
    await agregarPrograma(user, "p1");
    await agregarPrograma(user, "p1");
    const seleccionados = screen.getByRole("list", { name: "Programas seleccionados" });
    expect(within(seleccionados).getAllByRole("listitem")).toHaveLength(1);
    await agregarPrograma(user, "p2");
    await user.click(screen.getByRole("button", { name: "Quitar Medicina" }));
    expect(screen.queryByRole("button", { name: "Quitar Medicina" })).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("al menos dos programas distintos");
  });

  it("presenta los cuatro informes de asistencia y conserva null como falta de datos", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Asistencia y desempeño/ }));
    await seleccionarPrograma(user, "p1");
    await user.type(screen.getByLabelText("Período académico"), "2026-2027");
    await screen.findByRole("option", { name: "2026-2027 · validado · h1" });
    await user.selectOptions(screen.getByLabelText("Horario (opcional)"), "h1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(
      await screen.findByRole("heading", { name: "Desempeño por horario y complejidad" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Correlación entre complejidad y asistencia" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Diez bloques con mayor inasistencia" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Solicitantes frente a su grupo" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Tasa de asistencia por horario y complejidad" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Correlación de complejidad y asistencia" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Tasa de inasistencia por bloque" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Asistencia de solicitantes frente a su grupo" }),
    ).toBeInTheDocument();
    expect(screen.getAllByText("Sin datos").length).toBeGreaterThan(0);
    expect(screen.queryByText(/primeros 20 de/)).not.toBeInTheDocument();
    expect(obtenerReporteAsistencia).toHaveBeenCalledWith(
      expect.objectContaining({ programaId: "p1", periodoAcademico: "2026-2027", horarioId: "h1" }),
      expect.any(AbortSignal),
    );
  });

  it("limpia el horario elegido al cambiar el programa del reporte", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Asistencia y desempeño/ }));
    await seleccionarPrograma(user, "p1");
    await screen.findByRole("option", { name: "2026-2027 · validado · h1" });
    await user.selectOptions(screen.getByLabelText("Horario (opcional)"), "h1");
    await seleccionarPrograma(user, "p-1");
    await screen.findByRole("option", { name: "2026-2027 · validado · h1" });
    expect(screen.getByLabelText("Horario (opcional)")).toHaveValue("");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await waitFor(() =>
      expect(obtenerReporteAsistencia).toHaveBeenLastCalledWith(
        expect.objectContaining({ programaId: "p-1", horarioId: undefined }),
        expect.any(AbortSignal),
      ),
    );
  });

  it("ordena tablas de asistencia y conserva los nulos al final", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(screen.getByRole("tab", { name: /Asistencia y desempeño/ }));
    await seleccionarPrograma(user, "p1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    const tabla = await screen.findByRole("table", { name: "Desempeño por horario y complejidad" });
    await user.click(within(tabla).getByRole("button", { name: /Tasa de asistencia/ }));
    const filas = within(tabla).getAllByRole("row");
    expect(filas[1]).toHaveTextContent("bajo");
    expect(filas[2]).toHaveTextContent("alto");
    expect(filas[2]).toHaveTextContent("Sin datos");
  });
});

describe("ordenación de reportes", () => {
  it("ordena en el servidor y reinicia la paginación al cambiar de columna", async () => {
    const user = userEvent.setup();
    renderPage();
    await seleccionarPrograma(user, "p-1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await screen.findByRole("cell", { name: "Medicina" });

    await user.click(screen.getByRole("button", { name: /Ordenar por Estado/ }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "horarios-generados",
        expect.objectContaining({ ordenarPor: "estado", direccion: "asc", page: 1 }),
        expect.any(AbortSignal),
      ),
    );

    await user.click(screen.getByRole("button", { name: /Ordenar por Estado/ }));
    await waitFor(() =>
      expect(listarReporte).toHaveBeenLastCalledWith(
        "horarios-generados",
        expect.objectContaining({ ordenarPor: "estado", direccion: "desc", page: 1 }),
        expect.any(AbortSignal),
      ),
    );
  });
});

describe("gráficos de reportes", () => {
  it("separa tramos sin datos y distingue las series en la leyenda", async () => {
    const user = userEvent.setup();
    renderPage();
    mocks.graficos.mockResolvedValue({
      graficos: [
        {
          id: "lineas",
          titulo: "Evolución",
          tipo: "lineas",
          ejeX: "Día",
          ejeY: "Total",
          series: [
            {
              nombre: "Primera",
              puntos: [
                { clave: "1", etiqueta: "Uno", valor: 1 },
                { clave: "2", etiqueta: "Dos", valor: null },
                { clave: "3", etiqueta: "Tres", valor: 3 },
              ],
            },
            {
              nombre: "Segunda",
              puntos: [
                { clave: "1", etiqueta: "Uno", valor: 2 },
                { clave: "2", etiqueta: "Dos", valor: 2 },
                { clave: "3", etiqueta: "Tres", valor: 4 },
              ],
            },
          ],
        },
      ],
    });
    await seleccionarPrograma(user, "p-1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    const grafico = await screen.findByRole("img", { name: "Evolución" });
    expect(grafico.querySelectorAll(".reportes-linea--0")).toHaveLength(2);
    expect(screen.getByText("Primera")).toHaveClass("reportes-leyenda--0");
    expect(screen.getByText("Segunda")).toHaveClass("reportes-leyenda--1");
  });

  it("presenta los indicadores y diferencia los valores sin datos", async () => {
    const user = userEvent.setup();
    renderPage();
    await seleccionarPrograma(user, "p-1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    expect(await screen.findByRole("heading", { name: "Horarios por estado" })).toBeInTheDocument();
    expect(screen.getByLabelText("Pendientes: sin datos")).toBeInTheDocument();
    expect(obtenerGraficosReporte).toHaveBeenCalledWith(
      "horarios-generados",
      expect.objectContaining({ programaId: "p-1" }),
      expect.any(AbortSignal),
    );
  });

  it("consulta nuevamente los gráficos cuando cambian los filtros", async () => {
    const user = userEvent.setup();
    renderPage();
    await seleccionarPrograma(user, "p-1");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await screen.findByRole("heading", { name: "Horarios por estado" });
    await seleccionarPrograma(user, "p-3");
    await user.click(screen.getByRole("button", { name: "Aplicar filtros" }));
    await waitFor(() =>
      expect(obtenerGraficosReporte).toHaveBeenLastCalledWith(
        "horarios-generados",
        expect.objectContaining({ programaId: "p-3" }),
        expect.any(AbortSignal),
      ),
    );
  });
});
