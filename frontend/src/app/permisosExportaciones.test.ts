import { describe, expect, it } from "vitest";
import { puedeConsultarReportes, puedeExportarListado } from "./permisosExportaciones";

describe("permisos de reportes y exportaciones", () => {
  it("reserva los reportes académicos a coordinadores y jefes", () => {
    expect(puedeConsultarReportes("coordinador")).toBe(true);
    expect(puedeConsultarReportes("jefeDepartamento")).toBe(true);
    expect(puedeConsultarReportes("administrador")).toBe(false);
    expect(puedeConsultarReportes("estudiante")).toBe(false);
  });

  it("aplica los permisos de cada listado", () => {
    expect(puedeExportarListado("administrador", "cuentas")).toBe(true);
    expect(puedeExportarListado("coordinador", "cuentas")).toBe(false);
    expect(puedeExportarListado("jefeDepartamento", "personas")).toBe(true);
    expect(puedeExportarListado("estudiante", "aulas")).toBe(true);
    expect(puedeExportarListado("jefeDepartamento", "matriculas")).toBe(false);
    expect(puedeExportarListado("estudiante", "matriculas")).toBe(true);
  });
});
