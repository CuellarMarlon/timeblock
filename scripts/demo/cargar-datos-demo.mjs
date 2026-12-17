#!/usr/bin/env node
// Carga y recorre los flujos funcionales de M6 con sesiones de cada perfil.
//
// Uso (con la API en marcha):
//   TIMEBLOCK_DEMO_ADMIN_USUARIO=... TIMEBLOCK_DEMO_ADMIN_CONTRASENA=... \
//   TIMEBLOCK_DEMO_CONTRASENA=... node scripts/demo/cargar-datos-demo.mjs

const args = process.argv.slice(2);
const API = (valorDe("--api") ?? "http://localhost:5131").replace(/\/+$/, "");
const COMPROBAR_RECHAZOS = !args.includes("--sin-rechazos");
// Programa una ventana futura para que las asignaciones iniciadas hoy sean
// válidas en las imparticiones utilizadas en el recorrido de asistencia.
const FECHA_INICIO = fechaIso(sumarDias(new Date(), 2));
const FECHA_FIN = fechaIso(sumarDias(new Date(FECHA_INICIO), 120));
const PERIODO = `${fechaDia(FECHA_INICIO)} - ${fechaDia(FECHA_FIN)}`;
const ADMIN_USUARIO = process.env.TIMEBLOCK_DEMO_ADMIN_USUARIO ?? process.env.TIMEBLOCK_ADMIN_USUARIO;
const ADMIN_CONTRASENA = process.env.TIMEBLOCK_DEMO_ADMIN_CONTRASENA ?? process.env.TIMEBLOCK_ADMIN_CONTRASENA;
const CONTRASENA_DEMO = process.env.TIMEBLOCK_DEMO_CONTRASENA;
const sesiones = { admin: null, jefe: null, coordinadores: {}, estudiantes: {} };
let cookieActual = null;

// Franjas semanales de los horarios generados.
const FRANJAS = [
  { diaSemana: "lunes", horaInicio: "08:00", horaFin: "09:30" },
  { diaSemana: "martes", horaInicio: "08:00", horaFin: "09:30" },
  { diaSemana: "miercoles", horaInicio: "08:00", horaFin: "09:30" },
  { diaSemana: "jueves", horaInicio: "08:00", horaFin: "09:30" },
];

function valorDe(opcion) {
  const i = args.indexOf(opcion);
  return i >= 0 ? args[i + 1] : undefined;
}

function fechaIso(fecha) {
  return fecha.toISOString().slice(0, 10);
}

function sumarDias(fecha, cantidad) {
  const resultado = new Date(fecha);
  resultado.setUTCDate(resultado.getUTCDate() + cantidad);
  return resultado;
}

function fechaDia(valor) {
  const [anio, mes, dia] = valor.split("-");
  return `${dia}-${mes}-${anio}`;
}

// ---------------------------------------------------------------------------
// Datos de la demostración
// ---------------------------------------------------------------------------

const JEFE = { nombre: "María Rodríguez Díaz", perfil: { tipo: "jefeDepartamento" } };

const COORDINADORES = {
  luis: { nombre: "Luis García Pérez", especialidad: "Bases de datos" },
  elena: { nombre: "Elena Martín Suárez", especialidad: "Programación" },
};

const PROGRAMAS = {
  informatica: { nombre: "Ingeniería Informática", planEstudio: "Plan 2024" },
  computacion: { nombre: "Ciencia de la Computación", planEstudio: "Plan 2023" },
};

const ASIGNATURAS = {
  bd2: "Bases de Datos II",
  declarativa: "Programación Declarativa",
  estadistica: "Estadística",
  optimizacion: "Optimización",
};

// Programa -> asignaturas del plan.
const PLANES = {
  informatica: ["bd2", "estadistica", "optimizacion"],
  computacion: ["bd2", "declarativa", "estadistica"],
};

// Luis genera y valida en Informática, pero en Computación solo valida: sirve
// para mostrar el rechazo 403 al crear un horario sin permiso de generación.
const AUTORIZACIONES = [
  {
    coordinador: "luis",
    programa: "informatica",
    fechaInicio: "2026-09-01",
    fechaFin: null,
    puedeGenerar: true,
    puedeValidar: true,
  },
  {
    coordinador: "elena",
    programa: "informatica",
    fechaInicio: "2026-09-01",
    fechaFin: null,
    puedeGenerar: false,
    puedeValidar: false,
  },
  {
    coordinador: "luis",
    programa: "computacion",
    fechaInicio: "2026-09-01",
    fechaFin: null,
    puedeGenerar: false,
    puedeValidar: true,
  },
  {
    coordinador: "elena",
    programa: "computacion",
    fechaInicio: "2026-09-01",
    fechaFin: "2027-07-31",
    puedeGenerar: true,
    puedeValidar: false,
  },
];

const ESTUDIANTES = [
  {
    nombre: "Ana Pérez López",
    edad: 20,
    grupo: "C311",
    coordinador: "luis",
    programas: ["informatica"],
  },
  {
    nombre: "Carlos Gómez Ruiz",
    edad: 21,
    grupo: "C311",
    coordinador: "luis",
    programas: ["informatica"],
  },
  {
    nombre: "Daniela Torres Vega",
    edad: 20,
    grupo: "C312",
    coordinador: "luis",
    programas: ["informatica", "computacion"],
  },
  {
    nombre: "Ernesto Blanco Ríos",
    edad: 22,
    grupo: "C312",
    coordinador: "elena",
    programas: ["computacion"],
  },
  {
    nombre: "Fernanda Castro Gil",
    edad: 19,
    grupo: "C311",
    coordinador: "elena",
    programas: ["computacion"],
  },
  {
    nombre: "Gabriel Ortiz Mena",
    edad: 21,
    grupo: "C312",
    coordinador: "elena",
    programas: ["computacion"],
  },
];

// El primer bloque se comparte entre los dos programas (RF15).
const BLOQUES = {
  bd2Intro: {
    descripcion: "Modelo relacional y álgebra relacional",
    asignatura: "bd2",
    tipo: "teoria",
    nivel: "bajo",
    coordinador: "luis",
    programas: ["informatica", "computacion"],
  },
  bd2Normal: {
    descripcion: "Dependencias funcionales y normalización",
    asignatura: "bd2",
    tipo: "teoria",
    nivel: "medio",
    coordinador: "luis",
    programas: ["informatica", "computacion"],
  },
  bd2Sql: {
    descripcion: "Consultas SQL con agregación",
    asignatura: "bd2",
    tipo: "practica",
    nivel: "medio",
    coordinador: "luis",
    programas: ["informatica"],
  },
  bd2Tx: {
    descripcion: "Transacciones y control de concurrencia",
    asignatura: "bd2",
    tipo: "laboratorio",
    nivel: "alto",
    coordinador: "luis",
    programas: ["informatica"],
  },
  estDescriptiva: {
    descripcion: "Estadística descriptiva",
    asignatura: "estadistica",
    tipo: "teoria",
    nivel: "bajo",
    coordinador: "luis",
    programas: ["informatica", "computacion"],
  },
  optLineal: {
    descripcion: "Programación lineal y método símplex",
    asignatura: "optimizacion",
    tipo: "practica",
    nivel: "alto",
    coordinador: "luis",
    programas: ["informatica"],
  },
  declHaskell: {
    descripcion: "Funciones de orden superior en Haskell",
    asignatura: "declarativa",
    tipo: "practica",
    nivel: "medio",
    coordinador: "elena",
    programas: ["computacion"],
  },
  declProlog: {
    descripcion: "Unificación y backtracking en Prolog",
    asignatura: "declarativa",
    tipo: "laboratorio",
    nivel: "alto",
    coordinador: "elena",
    programas: ["computacion"],
  },
};

// Los horarios se generan automáticamente: los bloques son los candidatos, en orden de prioridad.
const HORARIOS = [
  {
    programa: "informatica",
    coordinador: "luis",
    bloques: ["bd2Intro", "bd2Normal", "bd2Sql", "bd2Tx", "estDescriptiva", "optLineal"],
    cantidadImparticiones: 12,
    proporciones: { teoria: 50, practica: 33, laboratorio: 17 },
    coberturaMinima: 100,
    nivelComplejidad: "medio",
  },
  {
    programa: "computacion",
    coordinador: "elena",
    bloques: ["bd2Intro", "declHaskell", "declProlog", "estDescriptiva"],
    cantidadImparticiones: 8,
    proporciones: { teoria: 50, practica: 25, laboratorio: 25 },
    coberturaMinima: 100,
    nivelComplejidad: "medio",
  },
];

function cuerpoGeneracion(h, ids) {
  return {
    programaId: ids.programas[h.programa],
    coordinadorId: ids.coordinadores[h.coordinador],
    fechaInicio: FECHA_INICIO,
    fechaFin: FECHA_FIN,
    franjas: FRANJAS,
    bloqueIds: h.bloques.map((clave) => ids.bloques[clave]),
    cantidadImparticiones: h.cantidadImparticiones,
    proporciones: h.proporciones,
    coberturaMinima: h.coberturaMinima,
    nivelComplejidad: h.nivelComplejidad,
  };
}

// ---------------------------------------------------------------------------
// Cliente HTTP
// ---------------------------------------------------------------------------

async function llamar(metodo, ruta, cuerpo, cookie = cookieActual) {
  let respuesta;
  try {
    respuesta = await fetch(API + ruta, {
      method: metodo,
      headers: {
        ...(cuerpo === undefined ? {} : { "Content-Type": "application/json" }),
        ...(cookie ? { Cookie: cookie } : {}),
      },
      body: cuerpo === undefined ? undefined : JSON.stringify(cuerpo),
    });
  } catch (error) {
    throw new Error(
      `No se pudo conectar con ${API}. ¿Está la API en marcha? (${error.cause?.code ?? error.message})`,
    );
  }
  const texto = await respuesta.text();
  const datos = texto ? JSON.parse(texto) : null;
  const setCookie = respuesta.headers.getSetCookie?.()[0] ?? respuesta.headers.get("set-cookie");
  return { status: respuesta.status, datos, cookie: setCookie?.split(";")[0] };
}

async function exigir(metodo, ruta, cuerpo, esperados, cookie = cookieActual) {
  const { status, datos } = await llamar(metodo, ruta, cuerpo, cookie);
  if (!esperados.includes(status)) {
    const detalle = datos?.detail ?? datos?.title ?? JSON.stringify(datos);
    throw new Error(
      `${metodo} ${ruta} respondió ${status} (se esperaba ${esperados.join(" o ")}): ${detalle}`,
    );
  }
  return { status, datos };
}

async function iniciarSesion(usuario, contrasena) {
  const respuesta = await llamar("POST", "/api/sesion", { usuario, contrasena }, null);
  if (respuesta.status !== 200 || !respuesta.cookie)
    throw new Error(`No se pudo iniciar sesión con la cuenta '${usuario}' (${respuesta.status}).`);
  return respuesta.cookie;
}

async function conSesion(cookie, operacion) {
  const anterior = cookieActual;
  cookieActual = cookie;
  try { return await operacion(); }
  finally { cookieActual = anterior; }
}

function q(parametros) {
  return new URLSearchParams(
    Object.entries(parametros).filter(([, v]) => v !== undefined),
  ).toString();
}

const resumen = { creados: 0, existentes: 0 };

function informar(creado, texto) {
  if (creado) resumen.creados++;
  else resumen.existentes++;
  console.log(`  ${creado ? "+ creado   " : "= existente"} ${texto}`);
}

// ---------------------------------------------------------------------------
// Carga idempotente
// ---------------------------------------------------------------------------

async function asegurarPersona(nombre, perfil) {
  const { datos } = await exigir(
    "GET",
    `/api/personas?${q({ nombre, tipoPerfil: perfil.tipo, pageSize: 100 })}`,
    undefined,
    [200],
  );
  const existente = datos.items.find((p) => p.nombre === nombre);
  if (existente) {
    informar(false, `${perfil.tipo}: ${nombre}`);
    return existente.id;
  }
  const { datos: creada } = await exigir("POST", "/api/personas", { nombre, perfil }, [201]);
  informar(true, `${perfil.tipo}: ${nombre}`);
  return creada.id;
}

async function asegurarCuentaDemo(personaId, clave, usuarioPredeterminado) {
  const variable = clave.toUpperCase();
  const usuarioConfigurado = process.env[`TIMEBLOCK_DEMO_${variable}_USUARIO`];
  const contrasena = process.env[`TIMEBLOCK_DEMO_${variable}_CONTRASENA`] ?? CONTRASENA_DEMO;
  const { datos } = await exigir(
    "GET", `/api/cuentas?${q({ personaId, pageSize: 100 })}`, undefined, [200], sesiones.admin,
  );
  const existente = datos.items.find((cuenta) => cuenta.personaId === personaId);
  const usuario = existente?.usuario ?? usuarioConfigurado ?? usuarioPredeterminado;
  if (existente && usuarioConfigurado && usuarioConfigurado !== existente.usuario)
    throw new Error(`La persona demo ya tiene la cuenta '${existente.usuario}'; configura TIMEBLOCK_DEMO_${variable}_USUARIO con ese usuario.`);
  if (!contrasena)
    throw new Error(`Falta TIMEBLOCK_DEMO_CONTRASENA o TIMEBLOCK_DEMO_${variable}_CONTRASENA para crear/iniciar la cuenta '${usuario}'.`);
  if (!existente) {
    await exigir("POST", "/api/cuentas", { personaId, usuario, contrasena }, [201], sesiones.admin);
    informar(true, `cuenta demo: ${usuario}`);
  } else {
    informar(false, `cuenta demo: ${usuario}`);
  }
  return iniciarSesion(usuario, contrasena);
}

async function asegurarPorNombre(recurso, etiqueta, cuerpo) {
  const { datos } = await exigir(
    "GET",
    `/api/${recurso}?${q({ nombre: cuerpo.nombre, pageSize: 100 })}`,
    undefined,
    [200],
  );
  const existente = datos.items.find((x) => x.nombre === cuerpo.nombre);
  if (existente) {
    informar(false, `${etiqueta}: ${cuerpo.nombre}`);
    return existente.id;
  }
  const { datos: creado } = await exigir("POST", `/api/${recurso}`, cuerpo, [201]);
  informar(true, `${etiqueta}: ${cuerpo.nombre}`);
  return creado.id;
}

async function asegurarAutorizacion(coordinadorId, programaId, a, etiqueta) {
  const ruta = `/api/coordinadores/${coordinadorId}/autorizaciones`;
  const { datos } = await exigir("GET", `${ruta}?${q({ programaId })}`, undefined, [200]);
  if (datos.some((x) => x.fechaInicio === a.fechaInicio)) {
    informar(false, `autorización: ${etiqueta}`);
    return;
  }
  const cuerpo = {
    programaId,
    fechaInicio: a.fechaInicio,
    fechaFin: a.fechaFin,
    puedeGenerar: a.puedeGenerar,
    puedeValidar: a.puedeValidar,
  };
  await exigir("POST", ruta, cuerpo, [201]);
  informar(true, `autorización: ${etiqueta}`);
}

async function asegurarBloque(b, ids) {
  return conSesion(sesiones.coordinadores[b.coordinador], async () => {
  const asignaturaId = ids.asignaturas[b.asignatura];
  const { datos } = await exigir(
    "GET",
    `/api/bloques?${q({ asignaturaId, tipoActividad: b.tipo, pageSize: 100 })}`,
    undefined,
    [200],
  );
  const existente = datos.items.find((x) => x.descripcion === b.descripcion);
  if (existente) {
    informar(false, `bloque: ${b.descripcion}`);
    return existente.id;
  }
  const cuerpo = {
    descripcion: b.descripcion,
    tipoActividad: b.tipo,
    nivelComplejidad: b.nivel,
    asignaturaId,
    coordinadorId: ids.coordinadores[b.coordinador],
    programasIds: b.programas.map((p) => ids.programas[p]),
  };
  const { datos: creado } = await exigir("POST", "/api/bloques", cuerpo, [201]);
  informar(true, `bloque: ${b.descripcion}`);
  return creado.id;
  });
}

// La generación necesita aulas: se crean dos de demostración si no existen.
async function asegurarAulas() {
  const { datos } = await exigir("GET", `/api/aulas?${q({ pageSize: 100 })}`, undefined, [200]);
  const existentes = datos.items.filter((x) => x.edificio.startsWith("Edificio Demo")).length;
  for (let i = existentes; i < 2; i++) {
    await exigir("POST", "/api/aulas", { edificio: `Edificio Demo ${i + 1}`, capacidad: 40 }, [201]);
    informar(true, `aula: Edificio Demo ${i + 1}`);
  }
  if (existentes >= 2) informar(false, "aulas de demostración");
}

async function asegurarHorario(h, ids) {
  return conSesion(sesiones.coordinadores[h.coordinador], async () => {
  const programaId = ids.programas[h.programa];
  const coordinadorId = ids.coordinadores[h.coordinador];
  const etiqueta = `horario ${PERIODO}: ${PROGRAMAS[h.programa].nombre}`;
  const { datos } = await exigir(
    "GET",
    `/api/horarios?${q({ programaId, periodoAcademico: PERIODO, pageSize: 100 })}`,
    undefined,
    [200],
  );
  const existente = datos.items.find((x) => x.coordinadorId === coordinadorId);
  if (existente) {
    informar(false, etiqueta);
    return existente.id;
  }
  const { datos: creado } = await exigir(
    "POST",
    "/api/horarios/generar",
    cuerpoGeneracion(h, ids),
    [201],
  );
  informar(true, etiqueta);
  return creado.id;
  });
}

async function cargar() {
  const ids = {
    coordinadores: {},
    programas: {},
    asignaturas: {},
    estudiantes: {},
    bloques: {},
    horarios: [],
  };

  console.log("Personas");
  ids.jefe = await asegurarPersona(JEFE.nombre, JEFE.perfil);
  for (const [clave, c] of Object.entries(COORDINADORES)) {
    ids.coordinadores[clave] = await asegurarPersona(c.nombre, {
      tipo: "coordinador",
      especialidad: c.especialidad,
    });
  }
  for (const e of ESTUDIANTES) {
    const perfil = {
      tipo: "estudiante",
      edad: e.edad,
      grupo: e.grupo,
      coordinadorId: ids.coordinadores[e.coordinador],
    };
    ids.estudiantes[e.nombre] = await asegurarPersona(e.nombre, perfil);
  }

  console.log("Cuentas de demostración");
  sesiones.jefe = await asegurarCuentaDemo(ids.jefe, "JEFE", "demo-jefe");
  for (const clave of Object.keys(COORDINADORES))
    sesiones.coordinadores[clave] = await asegurarCuentaDemo(ids.coordinadores[clave], `COORDINADOR_${clave}`, `demo-${clave}`);
  for (let i = 0; i < ESTUDIANTES.length; i++) {
    const clave = `ESTUDIANTE_${i + 1}`;
    sesiones.estudiantes[ESTUDIANTES[i].nombre] = await asegurarCuentaDemo(
      ids.estudiantes[ESTUDIANTES[i].nombre], clave, `demo-estudiante-${i + 1}`,
    );
  }

  console.log("Programas y asignaturas");
  for (const [clave, p] of Object.entries(PROGRAMAS)) {
    ids.programas[clave] = await asegurarPorNombre("programas", "programa", p);
  }
  for (const [clave, nombre] of Object.entries(ASIGNATURAS)) {
    ids.asignaturas[clave] = await asegurarPorNombre("asignaturas", "asignatura", { nombre });
  }
  for (const [programa, asignaturas] of Object.entries(PLANES)) {
    for (const a of asignaturas) {
      // La asociación es idempotente: responde 204 aunque ya exista.
      await exigir(
        "PUT",
        `/api/programas/${ids.programas[programa]}/asignaturas/${ids.asignaturas[a]}`,
        undefined,
        [204],
      );
    }
    console.log(
      `  = asociado   ${PROGRAMAS[programa].nombre}: ${asignaturas.map((a) => ASIGNATURAS[a]).join(", ")}`,
    );
  }

  console.log("Autorizaciones");
  for (const a of AUTORIZACIONES) {
    const etiqueta = `${COORDINADORES[a.coordinador].nombre} en ${PROGRAMAS[a.programa].nombre}`;
    await asegurarAutorizacion(
      ids.coordinadores[a.coordinador],
      ids.programas[a.programa],
      a,
      etiqueta,
    );
  }

  console.log("Matrículas");
  for (const e of ESTUDIANTES) {
    for (const p of e.programas) {
      const { status } = await exigir(
        "POST",
        `/api/programas/${ids.programas[p]}/matriculas`,
        { estudianteId: ids.estudiantes[e.nombre] },
        [201, 409],
      );
      informar(status === 201, `matrícula: ${e.nombre} en ${PROGRAMAS[p].nombre}`);
    }
  }

  console.log("Bloques de contenido");
  for (const [clave, b] of Object.entries(BLOQUES)) {
    ids.bloques[clave] = await asegurarBloque(b, ids);
  }

  console.log("Aulas");
  await asegurarAulas();

  console.log("Horarios");
  for (const h of HORARIOS) {
    ids.horarios.push(await asegurarHorario(h, ids));
  }

  return ids;
}

async function asegurarAprobado(horarioConfigurado, horarioId) {
  const creador = sesiones.coordinadores[horarioConfigurado.coordinador];
  let { datos: detalle } = await exigir("GET", `/api/horarios/${horarioId}`, undefined, [200], creador);
  if (detalle.estado === "generado") {
    await exigir("POST", `/api/horarios/${horarioId}/enviar-validacion`, undefined, [204], creador);
    detalle.estado = "pendienteValidacion";
  }
  if (detalle.estado === "pendienteValidacion") {
    const validador = Object.keys(COORDINADORES).find((clave) => AUTORIZACIONES.some((a) =>
      a.coordinador === clave && a.programa === horarioConfigurado.programa && a.puedeValidar));
    if (!validador) throw new Error(`No hay un validador autorizado para ${PROGRAMAS[horarioConfigurado.programa].nombre}.`);
    await exigir("POST", `/api/horarios/${horarioId}/validar`,
      { observaciones: "Validado en el recorrido reproducible de M6." }, [200], sesiones.coordinadores[validador]);
    detalle.estado = "enRevision";
  }
  if (detalle.estado === "enRevision") {
    await exigir("POST", `/api/horarios/${horarioId}/revision`,
      { decision: "aprobado", observaciones: "Aprobado en el recorrido reproducible de M6." }, [201], sesiones.jefe);
    detalle.estado = "aprobado";
  }
  if (detalle.estado !== "aprobado") throw new Error(`El horario ${horarioId} está en estado ${detalle.estado}.`);
  informar(false, `validación y revisión: ${PROGRAMAS[horarioConfigurado.programa].nombre}`);
}

async function asegurarAsignacionesYAsistencia(horarioConfigurado, horarioId, ids) {
  const cookie = sesiones.coordinadores[horarioConfigurado.coordinador];
  const estudiantes = ESTUDIANTES.filter((e) => e.programas.includes(horarioConfigurado.programa))
    .map((e) => ids.estudiantes[e.nombre]);
  await exigir("POST", `/api/horarios/${horarioId}/asignaciones`, {
    coordinadorId: ids.coordinadores[horarioConfigurado.coordinador], estudiantesIds: estudiantes,
  }, [200], cookie);
  const { datos: asignaciones } = await exigir("GET",
    `/api/horarios/${horarioId}/asignaciones?vigentes=true&pageSize=100`, undefined, [200], cookie);
  const { datos: horario } = await exigir("GET", `/api/horarios/${horarioId}`, undefined, [200], cookie);
  const clase = horario.bloques[0];
  if (!clase) throw new Error(`El horario ${horarioId} no tiene imparticiones.`);
  for (let i = 0; i < asignaciones.items.length; i++) {
    const estado = ["presente", "tardanza", "ausente", "justificada"][i % 4];
    await exigir("PUT", `/api/horarios/${horarioId}/imparticiones/${clase.bloqueId}/${clase.fecha}/asistencias/${asignaciones.items[i].estudianteId}`,
      { estado }, [200, 201], cookie);
  }
  informar(true, `asignación y asistencia: ${PROGRAMAS[horarioConfigurado.programa].nombre}`);
}

async function asegurarSolicitudRechazada(ids) {
  const estudiante = ESTUDIANTES[0];
  const horarioId = ids.horarios[0];
  const cookie = sesiones.estudiantes[estudiante.nombre];
  const { datos: lista } = await exigir("GET",
    `/api/solicitudes-cambio?${q({ horarioOriginalId: horarioId, pageSize: 100 })}`, undefined, [200], cookie);
  let solicitud = lista.items.find((x) => x.estado === "pendiente" || x.estado === "enRevision");
  if (!solicitud) {
    const { datos } = await exigir("POST", "/api/solicitudes-cambio", {
      horarioOriginalId: horarioId,
      motivo: "Solicitud del recorrido reproducible de M6.",
      coordinadorApoyoId: ids.coordinadores.elena,
    }, [201], cookie);
    solicitud = datos;
    informar(true, "solicitud de cambio del estudiante");
  }
  await conSesion(sesiones.coordinadores.luis, async () => {
    if (solicitud.estado === "pendiente") {
      const { datos } = await exigir("POST", `/api/solicitudes-cambio/${solicitud.id}/revision`, undefined, [200]);
      solicitud = datos;
    }
    if (solicitud.estado === "enRevision") {
      await exigir("POST", `/api/solicitudes-cambio/${solicitud.id}/rechazo`,
        { resultado: "Rechazada en el recorrido reproducible de M6." }, [200]);
      informar(true, "solicitud revisada y resuelta por coordinador");
    }
  });
}

async function comprobarReportesYExportaciones(ids) {
  const programaId = ids.programas.informatica;
  const coordinadorId = ids.coordinadores.luis;
  const cookie = sesiones.coordinadores.luis;
  const rutas = [
    `/api/reportes/horarios-generados?programaId=${programaId}`,
    `/api/reportes/bloques-mas-impartidos?programaId=${programaId}`,
    `/api/reportes/horarios-validados?coordinadorId=${coordinadorId}`,
    `/api/reportes/comparacion-programas?programaIds=${ids.programas.informatica}&programaIds=${ids.programas.computacion}`,
  ];
  for (const ruta of rutas) {
    const { status } = await llamar("GET", ruta, undefined, cookie);
    if (status !== 200) throw new Error(`El reporte ${ruta} respondió ${status}.`);
  }
  let asistencia = await llamar("GET", `/api/reportes/asistencia-desempeno?programaId=${programaId}`, undefined, cookie);
  if (asistencia.status !== 200) throw new Error(`El reporte de asistencia respondió ${asistencia.status}.`);
  if (process.env.TIMEBLOCK_DEMO_ESPERAR_SINCRONIZACION === "1") {
    for (let intento = 0; intento < 24 && asistencia.datos.desempenoHorarios.length === 0; intento++) {
      await new Promise((resolver) => setTimeout(resolver, 5000));
      asistencia = await llamar("GET", `/api/reportes/asistencia-desempeno?programaId=${programaId}`, undefined, cookie);
      if (asistencia.status !== 200) throw new Error(`El reporte de asistencia respondió ${asistencia.status}.`);
    }
    if (asistencia.datos.desempenoHorarios.length === 0)
      throw new Error("La sincronización no publicó datos en ClickHouse en los 120 segundos esperados.");
    console.log("  ok   datos históricos visibles desde ClickHouse");
  } else {
    console.log(`  = asistencia en ClickHouse: ${asistencia.datos.desempenoHorarios.length} filas; establece TIMEBLOCK_DEMO_ESPERAR_SINCRONIZACION=1 para esperarla.`);
  }
  for (const ruta of [...rutas, `/api/reportes/asistencia-desempeno?programaId=${programaId}`]) {
    const rutaPdf = ruta.replace("/api/reportes/", "/api/exportaciones/reportes/");
    for (const sesion of [cookie, sesiones.jefe]) {
      const pdf = await fetch(`${API}${rutaPdf}`, { headers: { Cookie: sesion, Accept: "application/pdf" } });
      if (pdf.status !== 200 || pdf.headers.get("content-type")?.split(";")[0] !== "application/pdf")
        throw new Error(`La exportación ${rutaPdf} respondió ${pdf.status}.`);
    }
    const denegado = await fetch(`${API}${rutaPdf}`, {
      headers: { Cookie: sesiones.estudiantes[ESTUDIANTES[0].nombre], Accept: "application/pdf" },
    });
    if (denegado.status !== 403) throw new Error(`El estudiante recibió ${denegado.status} para ${rutaPdf}; se esperaba 403.`);
  }
  for (const [ruta, cookie, etiqueta] of [
    ["/api/exportaciones/mis-datos", sesiones.estudiantes[ESTUDIANTES[0].nombre], "personal"],
    ["/api/exportaciones/listados/cuentas", sesiones.admin, "administrativa de cuentas"],
  ]) {
    const respuesta = await fetch(`${API}${ruta}`, { headers: { Cookie: cookie, Accept: "application/pdf" } });
    if (respuesta.status !== 200 || respuesta.headers.get("content-type")?.split(";")[0] !== "application/pdf")
      throw new Error(`La exportación ${etiqueta} respondió ${respuesta.status}.`);
  }
  console.log("  ok   reportes y PDF de perfiles autorizados");
}

// ---------------------------------------------------------------------------
// Rechazos esperados
// ---------------------------------------------------------------------------

async function comprobarRechazos(ids) {
  const casos = [
    {
      texto: "Estudiante con edad 0",
      esperado: 400,
      llamada: () =>
        llamar("POST", "/api/personas", {
          nombre: "Estudiante inválido",
          perfil: {
            tipo: "estudiante",
            edad: 0,
            grupo: "C311",
            coordinadorId: ids.coordinadores.luis,
          },
        }),
    },
    {
      texto: "Estudiante cuyo coordinador es un jefe de departamento",
      esperado: 404,
      llamada: () =>
        llamar("POST", "/api/personas", {
          nombre: "Estudiante sin coordinador válido",
          perfil: { tipo: "estudiante", edad: 20, grupo: "C311", coordinadorId: ids.jefe },
        }),
    },
    {
      texto: "Matrícula repetida",
      esperado: 409,
      llamada: () =>
        llamar("POST", `/api/programas/${ids.programas.informatica}/matriculas`, {
          estudianteId: ids.estudiantes[ESTUDIANTES[0].nombre],
        }),
    },
    {
      texto: "Bloque duplicado con otros espacios y mayúsculas",
      esperado: 409,
      cookie: sesiones.coordinadores.luis,
      llamada: () =>
        llamar("POST", "/api/bloques", {
          descripcion: "  MODELO relacional   y álgebra RELACIONAL ",
          tipoActividad: "teoria",
          nivelComplejidad: "bajo",
          asignaturaId: ids.asignaturas.bd2,
          coordinadorId: ids.coordinadores.luis,
          programasIds: [],
        }),
    },
    {
      texto: "Bloque de Optimización asociado a Computación, que no tiene esa asignatura (RII03)",
      esperado: 400,
      cookie: sesiones.coordinadores.luis,
      llamada: () =>
        llamar(
          "PUT",
          `/api/bloques/${ids.bloques.optLineal}/programas/${ids.programas.computacion}`,
        ),
    },
    {
      texto: "Generar un horario con un coordinador sin permiso de generación en el programa (RII01)",
      esperado: 403,
      cookie: sesiones.coordinadores.luis,
      llamada: () =>
        llamar("POST", "/api/horarios/generar", {
          ...cuerpoGeneracion(HORARIOS[1], ids),
          coordinadorId: ids.coordinadores.luis,
        }),
    },
    {
      texto: "Generar un horario con un bloque que no está asociado al programa",
      esperado: 409,
      cookie: sesiones.coordinadores.elena,
      llamada: () =>
        llamar("POST", "/api/horarios/generar", {
          ...cuerpoGeneracion(HORARIOS[1], ids),
          bloqueIds: [ids.bloques.bd2Sql],
        }),
    },
    {
      texto: "Generar más imparticiones que espacios disponibles (sin solución comprobada)",
      esperado: 409,
      cookie: sesiones.coordinadores.elena,
      llamada: () =>
        llamar("POST", "/api/horarios/generar", {
          ...cuerpoGeneracion(HORARIOS[1], ids),
          cantidadImparticiones: 900,
          coberturaMinima: 0,
        }),
    },
    {
      texto: "La creación manual de M4 ya no existe",
      esperado: 405,
      cookie: sesiones.coordinadores.luis,
      llamada: () => llamar("POST", "/api/horarios", {}),
    },
  ];

  console.log("Rechazos esperados");
  let fallos = 0;
  for (const caso of casos) {
    const { status, datos } = await conSesion(caso.cookie ?? sesiones.admin, caso.llamada);
    const ok = status === caso.esperado;
    if (!ok) fallos++;
    const detalle = datos?.detail ?? datos?.title ?? "";
    console.log(
      `  ${ok ? "ok   " : "FALLO"} ${status} (esperado ${caso.esperado}) ${caso.texto}${detalle ? ` — ${detalle}` : ""}`,
    );
  }
  return fallos;
}

// ---------------------------------------------------------------------------

async function main() {
  if (!ADMIN_USUARIO || !ADMIN_CONTRASENA)
    throw new Error("Define TIMEBLOCK_DEMO_ADMIN_USUARIO y TIMEBLOCK_DEMO_ADMIN_CONTRASENA para iniciar sesión como administrador.");
  sesiones.admin = await iniciarSesion(ADMIN_USUARIO, ADMIN_CONTRASENA);
  cookieActual = sesiones.admin;
  console.log(`API: ${API}\n`);
  const ids = await cargar();
  console.log(`\n${resumen.creados} registros creados y ${resumen.existentes} ya existentes.`);

  console.log("\nValidación, revisión y asignación");
  for (let i = 0; i < HORARIOS.length; i++) {
    await asegurarAprobado(HORARIOS[i], ids.horarios[i]);
    await asegurarAsignacionesYAsistencia(HORARIOS[i], ids.horarios[i], ids);
  }

  console.log("\nSolicitudes de cambio");
  await asegurarSolicitudRechazada(ids);

  console.log("\nReportes y exportaciones");
  await comprobarReportesYExportaciones(ids);

  let fallos = 0;
  if (COMPROBAR_RECHAZOS) {
    console.log("");
    fallos = await comprobarRechazos(ids);
  }

  console.log("\nHorarios de la demostración:");
  for (const id of ids.horarios) console.log(`  ${API}/api/horarios/${id}`);
  console.log(`  período ${PERIODO}`);
  console.log("  para incluir datos del almacén, habilita Analitica:Sincronizacion:Habilitada, usa un intervalo corto y define TIMEBLOCK_DEMO_ESPERAR_SINCRONIZACION=1.");

  if (fallos > 0) {
    console.error(`\n${fallos} rechazos no dieron el código esperado.`);
    process.exitCode = 1;
  }
}

main().catch((error) => {
  console.error(`\nError: ${error.message}`);
  process.exitCode = 1;
});
