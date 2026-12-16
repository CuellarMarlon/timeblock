import { afterEach, describe, expect, it, vi } from "vitest";
import { apiClient } from "./client";
import {
  aprobarSolicitudCambio,
  cancelarSolicitudCambio,
  cambiarApoyoSolicitud,
  crearSolicitudCambio,
  listarBandejaSolicitudes,
  listarCoordinadoresApoyo,
  listarMisSolicitudes,
  obtenerSolicitudCambio,
  ponerSolicitudEnRevision,
  rechazarSolicitudCambio,
} from "./solicitudesCambio";

describe("servicio API de solicitudes de cambio", () => {
  afterEach(() => vi.restoreAllMocks());

  it("crea una solicitud con el contrato del backend", async () => {
    const post = vi.spyOn(apiClient, "post").mockResolvedValue({});
    const request = {
      horarioOriginalId: "horario-1",
      motivo: "Conflicto con otra actividad.",
      coordinadorApoyoId: "coordinador-1",
    };

    await crearSolicitudCambio(request);

    expect(post).toHaveBeenCalledWith("/api/solicitudes-cambio", request);
  });

  it("consulta las solicitudes propias con filtros y paginación", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({});
    const signal = new AbortController().signal;
    const filtros = {
      estado: "pendiente" as const,
      horarioOriginalId: "horario-1",
      page: 2,
      pageSize: 10,
    };

    await listarMisSolicitudes(filtros, signal);

    expect(get).toHaveBeenCalledWith("/api/solicitudes-cambio", {
      query: filtros,
      signal,
    });
  });

  it("consulta la bandeja del coordinador", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({});
    const filtros = { estado: "enRevision" as const, page: 1, pageSize: 20 };

    await listarBandejaSolicitudes(filtros);

    expect(get).toHaveBeenCalledWith("/api/solicitudes-cambio/bandeja", {
      query: filtros,
      signal: undefined,
    });
  });

  it("consulta el detalle de una solicitud", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue({});

    await obtenerSolicitudCambio("solicitud-1");

    expect(get).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1",
      { signal: undefined },
    );
  });

  it("cambia el coordinador de apoyo", async () => {
    const put = vi.spyOn(apiClient, "put").mockResolvedValue({});
    const request = { coordinadorApoyoId: "coordinador-2" };

    await cambiarApoyoSolicitud("solicitud-1", request);

    expect(put).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1/apoyo",
      request,
    );
  });

  it("consulta los coordinadores habilitados para dar apoyo", async () => {
    const get = vi.spyOn(apiClient, "get").mockResolvedValue([]);

    await listarCoordinadoresApoyo("horario-1");

    expect(get).toHaveBeenCalledWith(
      "/api/horarios/horario-1/coordinadores-apoyo",
      { signal: undefined },
    );
  });

  it("pone una solicitud en revisión sin enviar un cuerpo", async () => {
    const post = vi.spyOn(apiClient, "post").mockResolvedValue({});

    await ponerSolicitudEnRevision("solicitud-1");

    expect(post).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1/revision",
    );
  });

  it("aprueba una solicitud con horario nuevo y resultado opcional", async () => {
    const post = vi.spyOn(apiClient, "post").mockResolvedValue({});
    const request = {
      horarioNuevoId: "horario-2",
      resultado: "Cambio aprobado.",
    };

    await aprobarSolicitudCambio("solicitud-1", request);

    expect(post).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1/aprobacion",
      request,
    );
  });

  it("rechaza una solicitud enviando el resultado", async () => {
    const post = vi.spyOn(apiClient, "post").mockResolvedValue({});
    const request = { resultado: "No hay plazas disponibles." };

    await rechazarSolicitudCambio("solicitud-1", request);

    expect(post).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1/rechazo",
      request,
    );
  });

  it("cancela una solicitud enviando el motivo cuando existe", async () => {
    const post = vi.spyOn(apiClient, "post").mockResolvedValue({});
    const request = { motivo: "Solicitud retirada." };

    await cancelarSolicitudCambio("solicitud-1", request);

    expect(post).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1/cancelacion",
      request,
    );
  });

  it("permite cancelar como estudiante sin enviar cuerpo", async () => {
    const post = vi.spyOn(apiClient, "post").mockResolvedValue({});

    await cancelarSolicitudCambio("solicitud-1");

    expect(post).toHaveBeenCalledWith(
      "/api/solicitudes-cambio/solicitud-1/cancelacion",
      undefined,
    );
  });
});
