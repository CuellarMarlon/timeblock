import { describe, expect, it } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { HorarioSemanal } from "./HorarioSemanal";

const catalogos = {
  programas: [],
  asignaturas: [
    { id: "a1", nombre: "Cálculo" },
    { id: "a2", nombre: "Álgebra" },
  ],
  coordinadores: [],
};

const aulas = [
  { id: "u1", edificio: "Edificio A", capacidad: 30 },
  { id: "u2", edificio: "Edificio B", capacidad: 45 },
];

function clase(extra: Record<string, unknown>) {
  return {
    bloqueId: "b1",
    descripcion: "Derivadas",
    asignaturaId: "a1",
    tipoActividad: "teoria",
    nivelComplejidad: "medio",
    fecha: "2026-09-07",
    horaInicio: "08:00",
    horaFin: "09:30",
    periodoImp: "09-2026 - 01-2027",
    aulaId: "u1",
    bloqueActivo: true,
    ...extra,
  };
}

const imparticiones = [
  clase({}),
  clase({
    bloqueId: "b2",
    descripcion: "Matrices",
    asignaturaId: "a2",
    tipoActividad: "practica",
    nivelComplejidad: "alto",
    fecha: "2026-09-09",
    horaInicio: "10:00",
    horaFin: "11:30",
    aulaId: "u2",
  }),
  clase({ bloqueId: "b3", descripcion: "Integrales", fecha: "2026-09-21" }),
];

function renderVista(lista: unknown[] = imparticiones, listaAulas = aulas) {
  return render(
    <MemoryRouter>
      <HorarioSemanal
        imparticiones={lista as never}
        catalogos={catalogos}
        aulas={listaAulas}
        periodo="09-2026 - 01-2027"
      />
    </MemoryRouter>,
  );
}

describe("HorarioSemanal", () => {
  it("muestra el período, la cantidad de semanas y la primera semana con asignatura, hora y aula", () => {
    renderVista();

    expect(screen.getByText("09-2026 - 01-2027")).toBeInTheDocument();
    expect(screen.getByText(/3 semanas · 3 clases/)).toBeInTheDocument();
    expect(
      screen.getByText("Semana 1 de 3: del 7 al 13 de septiembre de 2026"),
    ).toBeInTheDocument();

    const filas = screen.getAllByRole("row").slice(1);
    expect(filas).toHaveLength(2);
    expect(filas[0]).toHaveTextContent("Lunes 7");
    expect(filas[0]).toHaveTextContent("08:00 – 09:30");
    expect(filas[0]).toHaveTextContent("Cálculo");
    expect(filas[0]).toHaveTextContent("Edificio A (capacidad 30)");
    expect(filas[1]).toHaveTextContent("Miércoles 9");
    expect(filas[1]).toHaveTextContent("Álgebra");
    expect(filas[1]).toHaveTextContent("Edificio B (capacidad 45)");
  });

  it("navega entre semanas, incluida una sin clases, y bloquea los extremos", async () => {
    const user = userEvent.setup();
    renderVista();

    expect(screen.getByRole("button", { name: "← Semana anterior" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "Semana siguiente →" }));
    expect(
      screen.getByText("Semana 2 de 3: del 14 al 20 de septiembre de 2026"),
    ).toBeInTheDocument();
    expect(screen.getByText("No hay clases programadas en esta semana.")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Semana siguiente →" }));
    expect(screen.getByRole("row", { name: /Integrales/ })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Semana siguiente →" })).toBeDisabled();

    await user.click(screen.getByRole("button", { name: "← Semana anterior" }));
    expect(screen.getByText("No hay clases programadas en esta semana.")).toBeInTheDocument();
  });

  it("permite saltar a cualquier semana del período", async () => {
    const user = userEvent.setup();
    renderVista();

    await user.selectOptions(screen.getByLabelText("Ir a la semana"), "2");

    expect(
      screen.getByText("Semana 3 de 3: del 21 al 27 de septiembre de 2026"),
    ).toBeInTheDocument();
    expect(screen.getByRole("row", { name: /Integrales/ })).toBeInTheDocument();
    expect(screen.getAllByRole("option")).toHaveLength(3);
  });

  it("muestra el detalle del bloque al elegirlo y lo oculta al cambiar de semana", async () => {
    const user = userEvent.setup();
    renderVista();

    await user.click(screen.getByRole("button", { name: "Matrices" }));

    const detalle = screen.getByRole("region", { name: "Detalle del bloque" });
    expect(within(detalle).getByRole("link", { name: "Matrices" })).toHaveAttribute(
      "href",
      "/bloques/b2",
    );
    expect(detalle).toHaveTextContent("Álgebra");
    expect(detalle).toHaveTextContent("Práctica");
    expect(detalle).toHaveTextContent("Alto");
    expect(detalle).toHaveTextContent("9 de septiembre de 2026");
    expect(detalle).toHaveTextContent("10:00 – 11:30");
    expect(detalle).toHaveTextContent("Edificio B (capacidad 45)");
    expect(detalle).toHaveTextContent("09-2026 - 01-2027");
    expect(screen.getByRole("button", { name: "Matrices" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );

    await user.click(screen.getByRole("button", { name: "Semana siguiente →" }));
    expect(screen.queryByRole("region", { name: "Detalle del bloque" })).not.toBeInTheDocument();
  });

  it("avisa cuando el aula no se pudo resolver o el bloque está inactivo", async () => {
    const user = userEvent.setup();
    renderVista([clase({ aulaId: "u9", bloqueActivo: false })], []);

    expect(screen.getByRole("row", { name: /Aula no disponible/ })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Derivadas" }));
    expect(screen.getByRole("region", { name: "Detalle del bloque" })).toHaveTextContent(
      "(inactivo)",
    );
  });

  it("indica cuando no hay clases programadas", () => {
    renderVista([]);

    expect(screen.getByText("Este horario no tiene clases programadas.")).toBeInTheDocument();
  });
});
