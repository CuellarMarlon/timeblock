import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ApiError } from "../../api/errors";
import { HorarioGenerarPage } from "./HorarioGenerarPage";

const mocks = vi.hoisted(() => ({
  cargarCatalogos: vi.fn(),
  listarBloques: vi.fn(),
  generarHorario: vi.fn(),
}));

vi.mock("../../api/catalogos", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/catalogos")>()),
  cargarCatalogos: mocks.cargarCatalogos,
}));
vi.mock("../../api/bloques", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/bloques")>()),
  listarBloques: mocks.listarBloques,
}));
vi.mock("../../api/generacion", async (importOriginal) => ({
  ...(await importOriginal<typeof import("../../api/generacion")>()),
  generarHorario: mocks.generarHorario,
}));

const catalogos = {
  programas: [
    { id: "p1", nombre: "Ingeniería Informática", planEstudio: "2024" },
    { id: "p2", nombre: "Matemática", planEstudio: "2024", activo: false },
  ],
  asignaturas: [
    { id: "a1", nombre: "Cálculo" },
    { id: "a2", nombre: "Álgebra" },
  ],
  coordinadores: [{ id: "c1", nombre: "Ana Pérez" }],
};

function bloque(id: string, descripcion: string, asignaturaId: string, extra = {}) {
  return {
    id,
    descripcion,
    asignaturaId,
    tipoActividad: "teoria",
    nivelComplejidad: "medio",
    activo: true,
    ...extra,
  };
}

const bloques = [
  bloque("b1", "Derivadas", "a1"),
  bloque("b2", "Integrales", "a1"),
  bloque("b3", "Límites", "a1"),
  bloque("b4", "Matrices", "a2"),
  bloque("b5", "Bloque retirado", "a2", { activo: false }),
];

const horarioGenerado = {
  id: "h9",
  programaId: "p1",
  periodoAcademico: "09-2026 - 01-2027",
  coordinadorId: "c1",
  fechaInicioAutorizacion: "2026-09-01",
  fechaCreacion: "2026-09-02T14:30:00Z",
  estado: "generado",
  cantTotalBloques: 18,
  parametros: {
    cantidadImparticiones: 50,
    proporciones: { teoria: 50, practica: 40, laboratorio: 10 },
    coberturaMinima: 80,
    nivelComplejidad: "medio",
  },
  resumen: {
    imparticiones: 50,
    bloquesDistintos: 18,
    porTipo: { teoria: 25, practica: 20, laboratorio: 5 },
    complejidadPromedio: 2.04,
    nivelComplejidad: "medio",
    cobertura: [
      { asignaturaId: "a1", bloquesSeleccionados: 10, bloquesRequeridos: 8, bloquesUtilizados: 9 },
    ],
  },
  bloques: [],
};

function renderPagina() {
  return render(
    <MemoryRouter initialEntries={["/horarios/generar"]}>
      <Routes>
        <Route path="/horarios/generar" element={<HorarioGenerarPage />} />
        <Route path="/horarios/:horarioId" element={<p>Detalle del horario</p>} />
      </Routes>
    </MemoryRouter>,
  );
}

type Usuario = ReturnType<typeof userEvent.setup>;

interface Opciones {
  omitir?: string[];
  bloquesElegidos?: string[];
}

async function llenar(user: Usuario, { omitir = [], bloquesElegidos }: Opciones = {}) {
  await screen.findByLabelText("Programa");
  const escribir = async (etiqueta: string, valor: string) => {
    if (omitir.includes(etiqueta)) return;
    await user.type(screen.getByLabelText(etiqueta), valor);
  };

  await user.selectOptions(screen.getByLabelText("Programa"), "p1");
  await user.selectOptions(screen.getByLabelText("Coordinador"), "c1");
  await escribir("Fecha de inicio", "2026-09-07");
  await escribir("Fecha de fin", "2027-01-29");
  await escribir("Hora de inicio de la franja 1", "08:00");
  await escribir("Hora de fin de la franja 1", "09:30");
  for (const nombre of bloquesElegidos ?? ["Derivadas", "Matrices"]) {
    await user.click(await screen.findByLabelText(`Incluir ${nombre}`));
  }
  await escribir("Cantidad de imparticiones", "50");
  await escribir("Cobertura mínima (%)", "80");
  await user.selectOptions(screen.getByLabelText("Nivel de complejidad"), "medio");
  await escribir("Teoría (%)", "50");
  await escribir("Práctica (%)", "40");
  await escribir("Laboratorio (%)", "10");
}

const enviar = () => screen.getByRole("button", { name: "Generar horario" });

describe("HorarioGenerarPage", () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mocks.cargarCatalogos.mockResolvedValue(catalogos);
    mocks.listarBloques.mockResolvedValue({
      items: bloques,
      page: 1,
      pageSize: 100,
      totalItems: bloques.length,
    });
  });

  it("muestra el formulario y pide elegir un programa antes de ver los bloques", async () => {
    renderPagina();

    expect(screen.getByText("Cargando datos del formulario…")).toBeInTheDocument();
    expect(await screen.findByRole("form", { name: "Generar horario" })).toBeInTheDocument();
    expect(
      screen.getByText("Selecciona primero un programa para ver sus bloques."),
    ).toBeInTheDocument();
    expect(mocks.listarBloques).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Día de la franja 1")).toHaveValue("lunes");
    expect(screen.queryByRole("option", { name: "Matemática" })).not.toBeInTheDocument();
  });

  it("carga solo los bloques activos del programa elegido", async () => {
    const user = userEvent.setup();
    renderPagina();

    await user.selectOptions(await screen.findByLabelText("Programa"), "p1");

    expect(await screen.findByLabelText("Incluir Derivadas")).toBeInTheDocument();
    expect(screen.getByLabelText("Incluir Matrices")).toBeInTheDocument();
    expect(screen.queryByLabelText("Incluir Bloque retirado")).not.toBeInTheDocument();
    expect(mocks.listarBloques.mock.calls[0][0]).toEqual({ programaId: "p1" });
  });

  it("valida todo el formulario sin llamar a la API", async () => {
    const user = userEvent.setup();
    renderPagina();
    await screen.findByLabelText("Programa");

    await user.click(enviar());

    expect(screen.getByText("Selecciona un programa.")).toBeInTheDocument();
    expect(screen.getByText("Selecciona el coordinador.")).toBeInTheDocument();
    expect(screen.getByText("La fecha de inicio es obligatoria.")).toBeInTheDocument();
    expect(screen.getByText("Indica la hora de inicio.")).toBeInTheDocument();
    expect(screen.getByText("La cantidad de imparticiones es obligatoria.")).toBeInTheDocument();
    expect(screen.getByText("Selecciona el nivel de complejidad.")).toBeInTheDocument();
    expect(screen.getByLabelText("Programa")).toHaveAttribute("aria-invalid", "true");
    expect(mocks.generarHorario).not.toHaveBeenCalled();
  });

  it("avisa cuando las proporciones no suman 100 %", async () => {
    const user = userEvent.setup();
    renderPagina();

    await llenar(user, { omitir: ["Laboratorio (%)"] });
    await user.type(screen.getByLabelText("Laboratorio (%)"), "20");
    await user.click(enviar());

    expect(
      screen.getByText("Las proporciones deben sumar 100 %. Ahora suman 110 %."),
    ).toBeInTheDocument();
    expect(mocks.generarHorario).not.toHaveBeenCalled();
  });

  it("permite agregar y quitar franjas semanales", async () => {
    const user = userEvent.setup();
    renderPagina();
    await screen.findByLabelText("Programa");

    await user.click(screen.getByRole("button", { name: "+ Agregar franja" }));
    expect(screen.getByLabelText("Día de la franja 2")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Quitar la franja 1" }));
    expect(screen.queryByLabelText("Día de la franja 2")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Día de la franja 1")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Quitar la franja 1" }));
    await user.click(enviar());
    expect(screen.getByText("Agrega al menos una franja semanal.")).toBeInTheDocument();
  });

  it("agrupa los candidatos por asignatura y deja reordenarlos", async () => {
    const user = userEvent.setup();
    renderPagina();

    await user.selectOptions(await screen.findByLabelText("Programa"), "p1");
    for (const nombre of ["Derivadas", "Integrales", "Matrices", "Límites"]) {
      await user.click(await screen.findByLabelText(`Incluir ${nombre}`));
    }

    const orden = screen.getByRole("group", { name: "Orden de los candidatos" });
    const calculo = within(orden).getByRole("heading", { name: "Cálculo" }).parentElement!;
    const nombres = () =>
      within(calculo)
        .getAllByRole("listitem")
        .map((item) => item.querySelector("span")?.textContent);
    expect(nombres()).toEqual(["Derivadas", "Integrales", "Límites"]);
    expect(within(orden).getByRole("heading", { name: "Álgebra" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Subir Derivadas" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Bajar Límites" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "Bajar Derivadas" }));
    expect(nombres()).toEqual(["Integrales", "Derivadas", "Límites"]);

    await user.click(screen.getByRole("button", { name: "Subir Límites" }));
    expect(nombres()).toEqual(["Integrales", "Límites", "Derivadas"]);
    expect(screen.getByText("4 bloques seleccionados")).toBeInTheDocument();
  });

  it("envía los datos con el orden elegido y muestra el resumen del resultado", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockResolvedValue(horarioGenerado);
    renderPagina();

    await llenar(user, { bloquesElegidos: ["Derivadas", "Integrales", "Matrices"] });
    await user.click(screen.getByRole("button", { name: "Bajar Derivadas" }));
    await user.click(enviar());

    expect(mocks.generarHorario).toHaveBeenCalledWith({
      programaId: "p1",
      coordinadorId: "c1",
      fechaInicio: "2026-09-07",
      fechaFin: "2027-01-29",
      franjas: [{ diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" }],
      bloqueIds: ["b2", "b1", "b4"],
      cantidadImparticiones: 50,
      proporciones: { teoria: 50, practica: 40, laboratorio: 10 },
      coberturaMinima: 80,
      nivelComplejidad: "medio",
    });

    expect(
      await screen.findByText("Horario generado correctamente con estado GENERADO."),
    ).toBeInTheDocument();
    const criterios = screen.getByRole("table", { name: "Resultado de cada criterio" });
    expect(within(criterios).getByText("Medio (promedio 2,04)")).toBeInTheDocument();
    expect(
      within(criterios).getByRole("row", { name: /Imparticiones 50 50 Cumple/ }),
    ).toBeInTheDocument();
    expect(within(criterios).getByRole("row", { name: /Complejidad.*Cumple/ })).toBeInTheDocument();

    const cobertura = screen.getByRole("table", { name: "Cobertura por asignatura" });
    expect(
      within(cobertura).getByRole("row", { name: /Cálculo 10 8 9 Cumple/ }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver horario por semanas" })).toHaveAttribute(
      "href",
      "/horarios/h9",
    );
  });

  it("marca como no cumplida la cobertura cuando no se alcanza", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockResolvedValue({
      ...horarioGenerado,
      resumen: {
        ...horarioGenerado.resumen,
        cobertura: [
          {
            asignaturaId: "a1",
            bloquesSeleccionados: 10,
            bloquesRequeridos: 8,
            bloquesUtilizados: 6,
          },
        ],
      },
    });
    renderPagina();

    await llenar(user);
    await user.click(enviar());

    const cobertura = await screen.findByRole("table", { name: "Cobertura por asignatura" });
    expect(
      within(cobertura).getByRole("row", { name: /Cálculo 10 8 6 No cumple/ }),
    ).toBeInTheDocument();
  });

  it("explica que no existe solución y conserva lo escrito", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockRejectedValue(
      new ApiError(409, {
        type: "https://timeblock/problemas/generacion/sin-solucion",
        title: "No hay solución",
        status: 409,
        detail: "La cantidad no encaja con las 20 semanas y la franja elegida.",
        errors: { cantidadImparticiones: ["El máximo posible es 20."] },
      }),
    );
    renderPagina();

    await llenar(user);
    await user.click(enviar());

    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("No existe una programación que cumpla los criterios");
    expect(alerta).toHaveTextContent(
      "La cantidad no encaja con las 20 semanas y la franja elegida.",
    );
    expect(alerta).toHaveTextContent("El máximo posible es 20.");
    expect(screen.getByLabelText("Cantidad de imparticiones")).toHaveValue(50);
    expect(screen.getByLabelText("Incluir Derivadas")).toBeChecked();
    expect(enviar()).toBeEnabled();
  });

  it("distingue una búsqueda interrumpida de la ausencia de solución", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockRejectedValue(
      new ApiError(503, { type: "generacion/busqueda-interrumpida", status: 503 }),
    );
    renderPagina();

    await llenar(user);
    await user.click(enviar());

    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("La búsqueda se interrumpió antes de terminar");
    expect(alerta).toHaveTextContent("no significa que no exista una solución");
    expect(alerta).not.toHaveTextContent("No existe una programación");
  });

  it("deja que el servidor decida los permisos: muestra el formulario y su rechazo", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockRejectedValue(
      new ApiError(403, {
        status: 403,
        detail: "El coordinador no tiene autorización vigente con permiso de generación.",
      }),
    );
    renderPagina();

    await llenar(user);
    await user.click(enviar());

    expect(mocks.generarHorario).toHaveBeenCalledTimes(1);
    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("El servidor no permitió generar el horario");
    expect(alerta).toHaveTextContent("autorización vigente");
  });

  it("muestra el error de la API cuando no es de la generación", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockRejectedValue(
      new ApiError(400, {
        title: "La solicitud contiene datos inválidos",
        status: 400,
        errors: { fechaFin: ["La fecha de fin no puede ser anterior a la de inicio."] },
      }),
    );
    renderPagina();

    await llenar(user);
    await user.click(enviar());

    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("La solicitud contiene datos inválidos");
    expect(alerta).toHaveTextContent("La fecha de fin no puede ser anterior a la de inicio.");
  });

  it("bloquea el botón mientras se genera", async () => {
    const user = userEvent.setup();
    mocks.generarHorario.mockReturnValue(new Promise(() => {}));
    renderPagina();

    await llenar(user);
    await user.click(enviar());

    expect(await screen.findByRole("button", { name: "Generando…" })).toBeDisabled();
    expect(mocks.generarHorario).toHaveBeenCalledTimes(1);
  });

  it("muestra el error y permite reintentar cuando fallan los catálogos", async () => {
    const user = userEvent.setup();
    mocks.cargarCatalogos.mockRejectedValueOnce(new ApiError(500)).mockResolvedValueOnce(catalogos);
    renderPagina();

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Reintentar" }));

    expect(await screen.findByRole("form", { name: "Generar horario" })).toBeInTheDocument();
  });
});
