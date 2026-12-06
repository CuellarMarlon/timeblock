import { describe, expect, it } from "vitest";
import {
  agruparPorSemana,
  diaDeLaSemana,
  diasEntre,
  etiquetaAula,
  formatearFechaLarga,
  formatearRangoSemana,
  horaCorta,
  inicioDeSemana,
  plantillaSemanal,
  tieneProgramacion,
} from "./semanas";

function clase(fecha: string, extra: Record<string, unknown> = {}) {
  return {
    bloqueId: "b1",
    descripcion: "Derivadas",
    asignaturaId: "a1",
    tipoActividad: "teoria" as const,
    nivelComplejidad: "medio" as const,
    fecha,
    horaInicio: "08:00",
    horaFin: "09:30",
    periodoImp: "09-2026 - 01-2027",
    aulaId: "u1",
    ...extra,
  };
}

describe("semanas", () => {
  it("calcula el lunes de cualquier día de la semana, domingo incluido", () => {
    expect(inicioDeSemana("2026-09-07")).toBe("2026-09-07");
    expect(inicioDeSemana("2026-09-09")).toBe("2026-09-07");
    expect(inicioDeSemana("2026-09-13")).toBe("2026-09-07");
    expect(inicioDeSemana("2026-09-14")).toBe("2026-09-14");
  });

  it("cruza el cambio de mes y de año sin desfases", () => {
    expect(inicioDeSemana("2027-01-01")).toBe("2026-12-28");
    expect(diasEntre("2026-09-07", "2027-01-29")).toBe(144);
  });

  it("nombra el día de la semana", () => {
    expect(diaDeLaSemana("2026-09-07")).toBe("lunes");
    expect(diaDeLaSemana("2026-09-09")).toBe("miercoles");
    expect(diaDeLaSemana("2026-09-12")).toBe("sabado");
    expect(diaDeLaSemana("2026-09-13")).toBe("domingo");
  });

  it("agrupa por semana e incluye las semanas intermedias sin clases", () => {
    const semanas = agruparPorSemana([
      clase("2026-09-21"),
      clase("2026-09-07"),
      clase("2026-09-09", { horaInicio: "10:00", horaFin: "11:30" }),
    ]);

    expect(semanas.map((semana) => semana.inicio)).toEqual([
      "2026-09-07",
      "2026-09-14",
      "2026-09-21",
    ]);
    expect(semanas[0].fin).toBe("2026-09-13");
    expect(semanas[0].imparticiones.map((c) => c.fecha)).toEqual(["2026-09-07", "2026-09-09"]);
    expect(semanas[1].imparticiones).toEqual([]);
    expect(agruparPorSemana([])).toEqual([]);
  });

  it("deduce la plantilla semanal sin repetir franjas ni incluir el domingo", () => {
    const franjas = plantillaSemanal([
      clase("2026-09-09", { horaInicio: "10:00:00", horaFin: "11:30:00" }),
      clase("2026-09-07"),
      clase("2026-09-14"),
      clase("2026-09-13"),
      clase("2026-09-08", { horaInicio: null, horaFin: null }),
    ]);

    expect(franjas).toEqual([
      { diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" },
      { diaSemana: "miercoles", horaInicio: "10:00", horaFin: "11:30" },
    ]);
  });

  it("distingue los horarios con programación de los de M4", () => {
    expect(tieneProgramacion([clase("2026-09-07")])).toBe(true);
    expect(tieneProgramacion([clase("2026-09-07", { horaInicio: null, horaFin: null })])).toBe(
      false,
    );
  });

  it("da formato a horas, fechas y rangos", () => {
    expect(horaCorta("08:00:00")).toBe("08:00");
    expect(horaCorta(null)).toBe("");
    expect(formatearFechaLarga("2026-09-07")).toBe("7 de septiembre de 2026");
    expect(formatearRangoSemana("2026-09-07", "2026-09-13")).toBe(
      "del 7 al 13 de septiembre de 2026",
    );
    expect(formatearRangoSemana("2026-09-28", "2026-10-04")).toBe(
      "del 28 de septiembre al 4 de octubre de 2026",
    );
    expect(formatearRangoSemana("2026-12-28", "2027-01-03")).toBe(
      "del 28 de diciembre de 2026 al 3 de enero de 2027",
    );
  });

  it("describe el aula o avisa cuando no se puede resolver", () => {
    const aulas = [{ id: "u1", edificio: "Edificio A", capacidad: 30 }];
    expect(etiquetaAula(aulas, "u1")).toBe("Edificio A (capacidad 30)");
    expect(etiquetaAula(aulas, "u2")).toBe("Aula no disponible");
    expect(etiquetaAula(aulas, null)).toBe("Sin aula");
  });
});
