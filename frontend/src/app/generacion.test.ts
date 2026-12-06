import { describe, expect, it } from "vitest";
import { ApiError } from "../api/errors";
import {
  construirSolicitud,
  franjaVacia,
  mensajeDeGeneracion,
  moverEnGrupo,
  validarGeneracion,
  type ValoresGeneracion,
} from "./generacion";

function valores(extra: Partial<ValoresGeneracion> = {}): ValoresGeneracion {
  return {
    programaId: "p1",
    coordinadorId: "c1",
    fechaInicio: "2026-09-07",
    fechaFin: "2027-01-29",
    franjas: [{ clave: 0, diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" }],
    bloqueIds: ["b1", "b2"],
    cantidadImparticiones: "50",
    proporciones: { teoria: "50", practica: "40", laboratorio: "10" },
    coberturaMinima: "80",
    nivelComplejidad: "medio",
    ...extra,
  };
}

const opciones = { exigirPrograma: true };

describe("validarGeneracion", () => {
  it("acepta unos datos completos y coherentes", () => {
    expect(validarGeneracion(valores(), opciones)).toEqual({});
  });

  it("no exige el programa al regenerar", () => {
    expect(validarGeneracion(valores({ programaId: "" }), { exigirPrograma: false })).toEqual({});
    expect(validarGeneracion(valores({ programaId: "" }), opciones).programaId).toBeDefined();
  });

  it("pide lo obligatorio cuando el formulario está vacío", () => {
    const errores = validarGeneracion(
      valores({
        programaId: "",
        coordinadorId: "",
        fechaInicio: "",
        fechaFin: "",
        franjas: [],
        bloqueIds: [],
        cantidadImparticiones: "",
        proporciones: { teoria: "", practica: "", laboratorio: "" },
        coberturaMinima: "",
        nivelComplejidad: "",
      }),
      opciones,
    );

    expect(Object.keys(errores).sort()).toEqual(
      [
        "bloqueIds",
        "cantidadImparticiones",
        "coberturaMinima",
        "coordinadorId",
        "fechaFin",
        "fechaInicio",
        "franjas",
        "nivelComplejidad",
        "programaId",
        "proporciones.laboratorio",
        "proporciones.practica",
        "proporciones.teoria",
      ].sort(),
    );
  });

  it("rechaza fechas invertidas o un período mayor de 366 días", () => {
    expect(
      validarGeneracion(valores({ fechaInicio: "2027-02-01", fechaFin: "2027-01-01" }), opciones)
        .fechaFin,
    ).toBe("La fecha de fin no puede ser anterior a la de inicio.");
    expect(
      validarGeneracion(valores({ fechaInicio: "2026-01-01", fechaFin: "2027-01-03" }), opciones)
        .fechaFin,
    ).toBe("El período no puede superar 366 días.");
    expect(
      validarGeneracion(valores({ fechaInicio: "2026-01-01", fechaFin: "2027-01-02" }), opciones),
    ).toEqual({});
  });

  it("valida las horas de cada franja", () => {
    const errores = validarGeneracion(
      valores({
        franjas: [
          { clave: 0, diaSemana: "lunes", horaInicio: "10:00", horaFin: "09:00" },
          { clave: 1, diaSemana: "martes", horaInicio: "", horaFin: "" },
        ],
      }),
      opciones,
    );

    expect(errores["franjas[0].horaFin"]).toBe("La hora de fin debe ser posterior a la de inicio.");
    expect(errores["franjas[1].horaInicio"]).toBe("Indica la hora de inicio.");
    expect(errores["franjas[1].horaFin"]).toBe("Indica la hora de fin.");
  });

  it("detecta franjas solapadas el mismo día y permite las contiguas", () => {
    const solapadas = validarGeneracion(
      valores({
        franjas: [
          { clave: 0, diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" },
          { clave: 1, diaSemana: "lunes", horaInicio: "09:00", horaFin: "10:30" },
        ],
      }),
      opciones,
    );
    expect(solapadas["franjas[1].horaInicio"]).toBe("Se solapa con otra franja del mismo día.");

    const contiguas = validarGeneracion(
      valores({
        franjas: [
          { clave: 0, diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" },
          { clave: 1, diaSemana: "lunes", horaInicio: "09:30", horaFin: "11:00" },
          { clave: 2, diaSemana: "martes", horaInicio: "08:00", horaFin: "09:30" },
        ],
      }),
      opciones,
    );
    expect(contiguas).toEqual({});
  });

  it.each([
    ["0", "La cantidad de imparticiones debe estar entre 1 y 1000."],
    ["1001", "La cantidad de imparticiones debe estar entre 1 y 1000."],
    ["10.5", "La cantidad de imparticiones debe ser un número entero."],
  ])("rechaza la cantidad %s", (cantidad, mensaje) => {
    expect(
      validarGeneracion(valores({ cantidadImparticiones: cantidad }), opciones)
        .cantidadImparticiones,
    ).toBe(mensaje);
  });

  it("exige que las proporciones sumen 100 y diga cuánto suman", () => {
    const errores = validarGeneracion(
      valores({ proporciones: { teoria: "50", practica: "40", laboratorio: "20" } }),
      opciones,
    );
    expect(errores.proporciones).toBe("Las proporciones deben sumar 100 %. Ahora suman 110 %.");
  });

  it("valida el rango de cada proporción y de la cobertura", () => {
    const errores = validarGeneracion(
      valores({
        proporciones: { teoria: "101", practica: "-1", laboratorio: "0" },
        coberturaMinima: "150",
      }),
      opciones,
    );
    expect(errores["proporciones.teoria"]).toBeDefined();
    expect(errores["proporciones.practica"]).toBeDefined();
    expect(errores["proporciones.laboratorio"]).toBeUndefined();
    expect(errores.proporciones).toBeUndefined();
    expect(errores.coberturaMinima).toBe("La cobertura mínima debe estar entre 0 y 100.");
  });

  it("limita la cantidad de bloques y de franjas", () => {
    const muchosBloques = Array.from({ length: 201 }, (_, i) => `b${i}`);
    const muchasFranjas = Array.from({ length: 31 }, (_, i) => franjaVacia(i));
    const errores = validarGeneracion(
      valores({ bloqueIds: muchosBloques, franjas: muchasFranjas }),
      opciones,
    );
    expect(errores.bloqueIds).toBe("No puedes seleccionar más de 200 bloques.");
    expect(errores.franjas).toBe("No puedes usar más de 30 franjas.");
  });
});

describe("construirSolicitud", () => {
  it("convierte los textos a números y no manda las claves internas de las franjas", () => {
    const solicitud = construirSolicitud(
      valores({
        cantidadImparticiones: " 50 ",
        proporciones: { teoria: "50", practica: "40", laboratorio: "10" },
      }),
    );

    expect(solicitud).toEqual({
      coordinadorId: "c1",
      fechaInicio: "2026-09-07",
      fechaFin: "2027-01-29",
      franjas: [{ diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" }],
      bloqueIds: ["b1", "b2"],
      cantidadImparticiones: 50,
      proporciones: { teoria: 50, practica: 40, laboratorio: 10 },
      coberturaMinima: 80,
      nivelComplejidad: "medio",
    });
  });
});

describe("moverEnGrupo", () => {
  const orden = ["a1", "b1", "a2", "b2", "a3"];

  it("intercambia con el vecino del mismo grupo sin tocar los demás", () => {
    expect(moverEnGrupo(orden, ["a1", "a2", "a3"], "a2", -1)).toEqual([
      "a2",
      "b1",
      "a1",
      "b2",
      "a3",
    ]);
    expect(moverEnGrupo(orden, ["a1", "a2", "a3"], "a2", 1)).toEqual([
      "a1",
      "b1",
      "a3",
      "b2",
      "a2",
    ]);
  });

  it("no cambia nada en los extremos del grupo", () => {
    expect(moverEnGrupo(orden, ["a1", "a2", "a3"], "a1", -1)).toBe(orden);
    expect(moverEnGrupo(orden, ["a1", "a2", "a3"], "a3", 1)).toBe(orden);
  });
});

describe("mensajeDeGeneracion", () => {
  it("distingue la ausencia comprobada de solución de una búsqueda interrumpida", () => {
    const sinSolucion = mensajeDeGeneracion(
      new ApiError(409, {
        type: "https://timeblock/problemas/generacion/sin-solucion",
        detail: "La cantidad no encaja con la plantilla.",
      }),
    );
    expect(sinSolucion?.titulo).toBe("No existe una programación que cumpla los criterios");
    expect(sinSolucion?.detalle).toBe("La cantidad no encaja con la plantilla.");

    const interrumpida = mensajeDeGeneracion(new ApiError(503));
    expect(interrumpida?.titulo).toBe("La búsqueda se interrumpió antes de terminar");
    expect(interrumpida?.detalle).toContain("no significa que no exista una solución");
  });

  it("reconoce el resto de conflictos de la generación y deja pasar los demás errores", () => {
    expect(
      mensajeDeGeneracion(new ApiError(409, { type: "generacion/estado-invalido" }))?.titulo,
    ).toBe("Este horario ya no se puede regenerar");
    expect(
      mensajeDeGeneracion(new ApiError(409, { type: "generacion/bloque-no-asociado" }))?.titulo,
    ).toBe("Algún bloque seleccionado no se puede usar en este programa");
    expect(mensajeDeGeneracion(new ApiError(403))?.titulo).toBe(
      "El servidor no permitió generar el horario",
    );
    expect(mensajeDeGeneracion(new ApiError(404))).toBeNull();
    expect(mensajeDeGeneracion(new Error("x"))).toBeNull();
  });
});
