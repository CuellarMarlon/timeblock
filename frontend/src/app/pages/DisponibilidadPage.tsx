import { useCallback, useId, useState, type FormEvent } from "react";
import { CalendarSearch, Search } from "lucide-react";
import {
  consultarDisponibilidadAulas,
  consultarDisponibilidadHorarios,
  type EstadoAula,
  type FiltrosDisponibilidad,
} from "../../api/disponibilidad";
import { ApiError } from "../../api/errors";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { Tabs } from "../components/Tabs";
import { usePermisosAulas } from "../permisosAulas";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./EstudianteRedesign.css";

const PAGE_SIZE = 20;

type Errores = Partial<Record<"fecha" | "horaInicio" | "horaFin", string>>;

/** Las horas pueden llegar como HH:mm:ss; se muestran como HH:mm. */
function hora(valor: string): string {
  return valor.slice(0, 5);
}

interface ResultadosProps {
  filtros: FiltrosDisponibilidad;
}

function ResultadosHorarios({ filtros }: ResultadosProps) {
  const [page, setPage] = useState(1);
  const load = useCallback(
    (signal: AbortSignal) =>
      consultarDisponibilidadHorarios(
        { fecha: filtros.fecha, horaInicio: filtros.horaInicio, horaFin: filtros.horaFin },
        { page, pageSize: PAGE_SIZE },
        signal,
      ),
    [filtros, page],
  );
  const horarios = useApiQuery(load);
  return (
    <QueryContent
      query={horarios}
      onRetry={horarios.reload}
      loadingLabel="Consultando horarios…"
      emptyMessage="No hay horarios ocupados en esta franja."
    >
      {(pagina) => (
        <div className="card">
          <table className="table">
            <thead>
              <tr>
                <th>Programa</th>
                <th>Período</th>
                <th>Estado</th>
                <th>Clases</th>
              </tr>
            </thead>
            <tbody>
              {pagina.items.map((h) => (
                <tr key={h.horarioId}>
                  <td>{h.programaNombre}</td>
                  <td>{h.periodo}</td>
                  <td>{h.estado}</td>
                  <td>
                    <ul className="plain-list">
                      {h.clases.map((c) => (
                        <li key={`${c.aulaId}-${c.fecha}-${c.horaInicio}`}>
                          {hora(c.horaInicio)}–{hora(c.horaFin)} · Aula {c.aulaId}
                        </li>
                      ))}
                    </ul>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          <Pagination
            label="Paginación de horarios"
            page={pagina.page}
            pageSize={pagina.pageSize}
            totalItems={pagina.totalItems}
            onPageChange={setPage}
          />
        </div>
      )}
    </QueryContent>
  );
}

/** Resultados de una consulta. Se vuelve a montar con cada consulta nueva. */
function ResultadosAulas({ filtros }: ResultadosProps) {
  const [page, setPage] = useState(1);

  const load = useCallback(
    (signal: AbortSignal) =>
      consultarDisponibilidadAulas(filtros, { page, pageSize: PAGE_SIZE }, signal),
    [filtros, page],
  );
  const aulas = useApiQuery(load);

  return (
    <QueryContent
      query={aulas}
      onRetry={aulas.reload}
      loadingLabel="Consultando disponibilidad…"
      emptyMessage="No hay aulas que coincidan con la consulta."
    >
      {(pagina) => (
        <div className="card">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Aula</th>
                <th scope="col">Edificio</th>
                <th scope="col">Capacidad</th>
                <th scope="col">Estado</th>
                <th scope="col">Ocupación en la franja</th>
              </tr>
            </thead>
            <tbody>
              {pagina.items.map((aula) => (
                <tr key={aula.aulaId}>
                  <td>{aula.aulaId}</td>
                  <td>{aula.edificio}</td>
                  <td>{aula.capacidad}</td>
                  <td>
                    <span className={`badge ${aula.ocupada ? "badge--ocupada" : "badge--libre"}`}>
                      {aula.ocupada ? "Ocupada" : "Libre"}
                    </span>
                  </td>
                  <td>
                    {aula.ocupaciones.length === 0 ? (
                      "—"
                    ) : (
                      <ul className="plain-list">
                        {aula.ocupaciones.map((o) => (
                          <li key={`${o.horarioId}-${o.fecha}-${o.horaInicio}`}>
                            {hora(o.horaInicio)}–{hora(o.horaFin)} · {o.programaNombre} ·{" "}
                            {o.periodo}
                          </li>
                        ))}
                      </ul>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          <Pagination
            label="Paginación de disponibilidad"
            page={pagina.page}
            pageSize={pagina.pageSize}
            totalItems={pagina.totalItems}
            onPageChange={setPage}
          />
        </div>
      )}
    </QueryContent>
  );
}

/** Consulta de disponibilidad y ocupación de aulas por fecha y franja horaria. */
export function DisponibilidadPage() {
  const headingId = useId();
  const permisos = usePermisosAulas();
  const [vista, setVista] = useState("aulas");

  const [fecha, setFecha] = useState("");
  const [horaInicio, setHoraInicio] = useState("");
  const [horaFin, setHoraFin] = useState("");
  const [edificio, setEdificio] = useState("");
  const [estado, setEstado] = useState<EstadoAula | "">("");
  const [errores, setErrores] = useState<Errores>({});
  const [consulta, setConsulta] = useState<{ id: number; filtros: FiltrosDisponibilidad } | null>(
    null,
  );

  function consultar(event: FormEvent) {
    event.preventDefault();

    const nuevos: Errores = {};
    if (!fecha) nuevos.fecha = "La fecha es obligatoria.";
    if (!horaInicio) nuevos.horaInicio = "La hora de inicio es obligatoria.";
    if (!horaFin) nuevos.horaFin = "La hora de fin es obligatoria.";
    if (horaInicio && horaFin && horaInicio >= horaFin) {
      nuevos.horaFin = "La hora de fin debe ser posterior a la de inicio.";
    }
    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0) return;

    setConsulta((anterior) => ({
      id: (anterior?.id ?? 0) + 1,
      filtros: {
        fecha,
        horaInicio,
        horaFin,
        edificio: edificio.trim() || undefined,
        estado: estado || undefined,
      },
    }));
  }

  return (
    <section className="module estudiante-redesign" aria-labelledby={headingId}>
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <CalendarSearch size={24} />
        </span>
        <div>
          <h1 id={headingId}>Disponibilidad</h1>
          <p>Consulta la ocupación de aulas y horarios en una fecha y franja horaria.</p>
        </div>
      </header>

      {permisos.cargando && <LoadingIndicator label="Comprobando permisos…" />}
      {permisos.sinSesion && <ErrorMessage error={new ApiError(401)} />}

      {permisos.puedeConsultar && (
        <>
          <Tabs
            label="Tipo de disponibilidad"
            tabs={[
              { id: "aulas", label: "Aulas" },
              { id: "horarios", label: "Horarios" },
            ]}
            active={vista}
            onChange={setVista}
          />
          <form
            className="module-form card form-card"
            aria-label="Consultar disponibilidad"
            onSubmit={consultar}
            noValidate
          >
            <div className="disponibilidad-franja">
              <div className="field">
                <label>
                  Fecha
                  <input
                    type="date"
                    value={fecha}
                    onChange={(e) => setFecha(e.target.value)}
                    aria-invalid={errores.fecha ? true : undefined}
                    aria-describedby={errores.fecha ? `${headingId}-fecha-error` : undefined}
                  />
                </label>
                {errores.fecha && (
                  <p className="field-error" id={`${headingId}-fecha-error`}>
                    {errores.fecha}
                  </p>
                )}
              </div>

              <div className="field">
                <label>
                  Hora de inicio
                  <input
                    type="time"
                    value={horaInicio}
                    onChange={(e) => setHoraInicio(e.target.value)}
                    aria-invalid={errores.horaInicio ? true : undefined}
                    aria-describedby={errores.horaInicio ? `${headingId}-inicio-error` : undefined}
                  />
                </label>
                {errores.horaInicio && (
                  <p className="field-error" id={`${headingId}-inicio-error`}>
                    {errores.horaInicio}
                  </p>
                )}
              </div>

              <div className="field">
                <label>
                  Hora de fin
                  <input
                    type="time"
                    value={horaFin}
                    onChange={(e) => setHoraFin(e.target.value)}
                    aria-invalid={errores.horaFin ? true : undefined}
                    aria-describedby={errores.horaFin ? `${headingId}-fin-error` : undefined}
                  />
                </label>
                {errores.horaFin && (
                  <p className="field-error" id={`${headingId}-fin-error`}>
                    {errores.horaFin}
                  </p>
                )}
              </div>
            </div>

            {vista === "aulas" && (
              <>
                <label>
                  Edificio (opcional)
                  <input
                    type="text"
                    value={edificio}
                    onChange={(e) => setEdificio(e.target.value)}
                  />
                </label>

                <label>
                  Estado
                  <select
                    value={estado}
                    onChange={(e) => setEstado(e.target.value as EstadoAula | "")}
                  >
                    <option value="">Todas</option>
                    <option value="libre">Solo libres</option>
                    <option value="ocupada">Solo ocupadas</option>
                  </select>
                </label>
              </>
            )}

            <div className="form-actions">
              <button type="submit" className="btn btn-primary">
                <Search size={17} aria-hidden="true" />
                Consultar
              </button>
            </div>
          </form>

          <div role="tabpanel" id={`panel-${vista}`} aria-labelledby={`tab-${vista}`}>
            {consulta && (
              <p className="estudiante-applied">
                Franja consultada: {consulta.filtros.fecha} · {consulta.filtros.horaInicio}–
                {consulta.filtros.horaFin}
                {vista === "aulas" && consulta.filtros.edificio
                  ? ` · Edificio: ${consulta.filtros.edificio}`
                  : ""}
                {vista === "aulas" && consulta.filtros.estado
                  ? ` · Estado: ${consulta.filtros.estado}`
                  : ""}
              </p>
            )}
            {consulta ? (
              vista === "aulas" ? (
                <ResultadosAulas key={consulta.id} filtros={consulta.filtros} />
              ) : (
                <ResultadosHorarios key={consulta.id} filtros={consulta.filtros} />
              )
            ) : (
              <p className="notice">Elige una fecha y una franja para ver la disponibilidad.</p>
            )}
          </div>
        </>
      )}
    </section>
  );
}
