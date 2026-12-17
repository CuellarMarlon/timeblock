import { useState } from "react";
import { beforeEach, expect, it, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { SelectorCandidatos } from "./SelectorCandidatos";

const mocks = vi.hoisted(() => ({ listar: vi.fn() }));
vi.mock("../../api/bloques", async (original) => ({
  ...(await original<typeof import("../../api/bloques")>()),
  listarBloques: mocks.listar,
}));

const bloque = (id: string, descripcion: string) => ({
  id,
  descripcion,
  asignaturaId: "a1",
  tipoActividad: "teoria",
  nivelComplejidad: "medio",
  coordinadorId: "c1",
  programasIds: ["p1"],
  activo: true,
});

function Formulario() {
  const [orden, setOrden] = useState<string[]>([]);
  return (
    <SelectorCandidatos
      programaId="p1"
      catalogos={{
        programas: [],
        coordinadores: [],
        asignaturas: [{ id: "a1", nombre: "Cálculo" }],
      }}
      orden={orden}
      onChange={setOrden}
    />
  );
}

beforeEach(() => {
  mocks.listar.mockReset();
  mocks.listar.mockImplementation((_filtros, paginacion) =>
    Promise.resolve({
      items: paginacion.page === 1 ? [bloque("b1", "Primero")] : [bloque("b2", "Segundo")],
      page: paginacion.page,
      pageSize: 100,
      totalItems: 101,
    }),
  );
});

it("conserva y ordena selecciones de distintas páginas", async () => {
  const user = userEvent.setup();
  render(<Formulario />);
  await user.click(await screen.findByLabelText("Incluir Primero"));
  await user.click(screen.getByRole("button", { name: "Siguiente" }));
  await user.click(await screen.findByLabelText("Incluir Segundo"));
  expect(screen.getByText("2 bloques seleccionados")).toBeInTheDocument();
  expect(screen.getByRole("button", { name: "Subir Segundo" })).toBeEnabled();
  await user.click(screen.getByRole("button", { name: "Subir Segundo" }));
  const lista = screen.getByRole("group", { name: "Orden de los candidatos" });
  expect(lista.textContent?.indexOf("Segundo")).toBeLessThan(
    lista.textContent?.indexOf("Primero") ?? -1,
  );
  await user.click(screen.getByRole("button", { name: "Quitar Primero" }));
  expect(screen.getByText("1 bloque seleccionado")).toBeInTheDocument();
});
