import { useCallback, useId, useRef, useState, type FormEvent } from "react";
import { Link } from "react-router-dom";
import { Plus, Trash2 } from "lucide-react";
import { NIVELES_COMPLEJIDAD } from "../../api/bloques";
import type { Catalogos } from "../../api/catalogos";
import { describeError } from "../../api/errors";
import {
  DIAS_SEMANA,
  generarHorario,
  regenerarHorario,
  type DatosGeneracion,
  type DiaSemana,
} from "../../api/generacion";
import type { Horario } from "../../api/horarios";
import { useApiMutation } from "../../api/useApiMutation";
import { ErrorMessage } from "../components/ErrorMessage";
import { ResumenHorario } from "../components/ResumenHorario";
import { SelectField } from "../components/SelectField";
import { SelectorCandidatos } from "../components/SelectorCandidatos";
import { SuccessMessage } from "../components/SuccessMessage";
import {
  construirSolicitud,
  franjaVacia,
  mensajeDeGeneracion,
  validarGeneracion,
  type ErroresGeneracion,
  type FranjaFormulario,
  type ValoresGeneracion,
} from "../generacion";
import { plantillaSemanal } from "../semanas";
import { regenerarDesdeRevision, type Revision } from "../../api/revisiones";
import "./BloquesHorarios.css";
import "./Generacion.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

interface GeneracionFormProps {
  catalogos: Catalogos;
  horario?: Horario;
  revision?: Revision;
  base?: Horario;
  coordinadorId?: string;
}

function valoresIniciales(
  horario?: Horario,
  revision?: Revision,
  coordinadorId?: string,
): ValoresGeneracion {
  const plantilla = horario ? plantillaSemanal(horario.bloques) : [];
  const parametros = horario?.parametros;
  return {
    programaId: horario?.programaId ?? revision?.programaId ?? "",
    coordinadorId: coordinadorId ?? horario?.coordinadorId ?? "",
    fechaInicio: "",
    fechaFin: "",
    franjas:
      plantilla.length > 0
        ? plantilla.map((franja, posicion) => ({ ...franja, clave: posicion }))
        : [franjaVacia(0)],
    bloqueIds: [],
    cantidadImparticiones: parametros ? String(parametros.cantidadImparticiones) : "",
    proporciones: {
      teoria: parametros ? String(parametros.proporciones.teoria) : "",
      practica: parametros ? String(parametros.proporciones.practica) : "",
      laboratorio: parametros ? String(parametros.proporciones.laboratorio) : "",
    },
    coberturaMinima: parametros ? String(parametros.coberturaMinima) : "",
    nivelComplejidad: parametros?.nivelComplejidad ?? "",
  };
}

interface CampoNumeroProps {
  etiqueta: string;
  value: string;
  onChange: (valor: string) => void;
  error?: string;
  tipo?: "number" | "date";
}

function CampoEntrada({ etiqueta, value, onChange, error, tipo = "number" }: CampoNumeroProps) {
  const errorId = `${useId()}-error`;
  return (
    <div className="field">
      <label>
        {etiqueta}
        <input
          type={tipo}
          value={value}
          aria-invalid={error ? true : undefined}
          aria-describedby={error ? errorId : undefined}
          onChange={(event) => onChange(event.target.value)}
        />
      </label>
      {error && (
        <p className="field-error" id={errorId}>
          {error}
        </p>
      )}
    </div>
  );
}

function ErrorGeneracion({ error }: { error: unknown }) {
  const mensaje = mensajeDeGeneracion(error);
  if (!mensaje) return <ErrorMessage error={error} />;

  const campos = Object.values(describeError(error).fieldErrors).flat();
  return (
    <div className="feedback feedback--error" role="alert">
      <p className="feedback__title">{mensaje.titulo}</p>
      {mensaje.detalle && <p>{mensaje.detalle}</p>}
      {campos.length > 0 && (
        <ul>
          {campos.map((campo) => (
            <li key={campo}>{campo}</li>
          ))}
        </ul>
      )}
    </div>
  );
}

export function GeneracionForm({
  catalogos,
  horario,
  revision,
  base,
  coordinadorId,
}: GeneracionFormProps) {
  const [valores, setValores] = useState<ValoresGeneracion>(() =>
    valoresIniciales(horario ?? base, revision, coordinadorId),
  );
  const [errores, setErrores] = useState<ErroresGeneracion>({});
  const siguienteClave = useRef(valores.franjas.length);

  const accion = useCallback(
    (datos: DatosGeneracion) => {
      if (revision) return regenerarDesdeRevision(revision.id, datos);
      return horario
        ? regenerarHorario(horario.id, datos)
        : generarHorario({ ...datos, programaId: valores.programaId });
    },
    [horario, revision, valores.programaId],
  );
  const generar = useApiMutation(accion);
  const enviando = generar.state.status === "loading";
  const regenerando = Boolean(horario) || Boolean(revision);

  function cambiar(parcial: Partial<ValoresGeneracion>) {
    setValores((actuales) => ({ ...actuales, ...parcial }));
  }

  function cambiarFranja(clave: number, parcial: Partial<FranjaFormulario>) {
    setValores((actuales) => ({
      ...actuales,
      franjas: actuales.franjas.map((franja) =>
        franja.clave === clave ? { ...franja, ...parcial } : franja,
      ),
    }));
  }

  function agregarFranja() {
    const clave = siguienteClave.current;
    siguienteClave.current += 1;
    setValores((actuales) => ({ ...actuales, franjas: [...actuales.franjas, franjaVacia(clave)] }));
  }

  function quitarFranja(clave: number) {
    setValores((actuales) => ({
      ...actuales,
      franjas: actuales.franjas.filter((franja) => franja.clave !== clave),
    }));
  }

  async function enviar(event: FormEvent) {
    event.preventDefault();
    const nuevos = validarGeneracion(valores, { exigirPrograma: !regenerando });
    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0) return;
    await generar.run(construirSolicitud(valores));
  }

  if (generar.state.status === "success") {
    const resultado = generar.state.data;
    return (
      <div className="module-form card form-card">
        <SuccessMessage
          message={
            revision
              ? "Horario sustituto generado. El original pasó a RECHAZADO."
              : regenerando
                ? "Horario regenerado correctamente."
                : "Horario generado correctamente con estado GENERADO."
          }
        />
        {resultado.resumen ? (
          <ResumenHorario
            resumen={resultado.resumen}
            parametros={resultado.parametros}
            catalogos={catalogos}
          />
        ) : (
          <p role="status">El servidor no devolvió el resumen de la generación.</p>
        )}
        <div className="form-actions">
          <Link className="btn" to="/horarios">
            Volver a los horarios
          </Link>
          <Link className="btn btn-primary" to={`/horarios/${resultado.id}`}>
            Ver horario por semanas
          </Link>
          <Link
            className="btn"
            to={horario ? `/horarios/${horario.id}` : revision ? "/revisiones" : "/horarios"}
          >
            Cancelar
          </Link>
        </div>
      </div>
    );
  }

  const programas = catalogos.programas.filter(
    (programa) => programa.activo !== false || programa.id === valores.programaId,
  );
  const coordinadores = catalogos.coordinadores.filter(
    (coordinador) => coordinador.activo !== false || coordinador.id === valores.coordinadorId,
  );

  return (
    <form
      className="module-form card form-card coord-generacion"
      onSubmit={enviar}
      noValidate
      aria-label={regenerando ? "Regenerar horario" : "Generar horario"}
    >
      <fieldset className="fieldset--plano coord-form-section">
        <legend>Programa y coordinación</legend>
        <p>Selecciona el contexto académico del horario.</p>
        <div className="campos-en-fila">
          <SelectField
            label="Programa"
            placeholder="Selecciona un programa"
            value={valores.programaId}
            options={programas.map((programa) => ({ value: programa.id, label: programa.nombre }))}
            error={errores.programaId}
            disabled={regenerando}
            onChange={(programaId) => cambiar({ programaId, bloqueIds: [] })}
          />

          <SelectField
            label="Coordinador"
            placeholder="Selecciona un coordinador"
            value={valores.coordinadorId}
            options={coordinadores.map((coordinador) => ({
              value: coordinador.id,
              label: coordinador.nombre,
            }))}
            error={errores.coordinadorId}
            onChange={(coordinadorId) => cambiar({ coordinadorId })}
          />
        </div>
      </fieldset>

      <fieldset className="fieldset--plano coord-form-section">
        <legend>Fechas del semestre</legend>
        <div className="campos-en-fila">
          <CampoEntrada
            tipo="date"
            etiqueta="Fecha de inicio"
            value={valores.fechaInicio}
            error={errores.fechaInicio}
            onChange={(fechaInicio) => cambiar({ fechaInicio })}
          />
          <CampoEntrada
            tipo="date"
            etiqueta="Fecha de fin"
            value={valores.fechaFin}
            error={errores.fechaFin}
            onChange={(fechaFin) => cambiar({ fechaFin })}
          />
        </div>
      </fieldset>

      <fieldset className="fieldset--plano coord-form-section">
        <legend>Franjas semanales disponibles</legend>
        <p>Indica los días y horas disponibles para la programación.</p>
        {valores.franjas.map((franja, posicion) => {
          const numero = posicion + 1;
          const errorInicio = errores[`franjas[${posicion}].horaInicio`];
          const errorFin = errores[`franjas[${posicion}].horaFin`];
          return (
            <div className="franja-fila" key={franja.clave}>
              <select
                aria-label={`Día de la franja ${numero}`}
                value={franja.diaSemana}
                onChange={(event) =>
                  cambiarFranja(franja.clave, { diaSemana: event.target.value as DiaSemana })
                }
              >
                {DIAS_SEMANA.map((dia) => (
                  <option key={dia.value} value={dia.value}>
                    {dia.label}
                  </option>
                ))}
              </select>
              <input
                type="time"
                aria-label={`Hora de inicio de la franja ${numero}`}
                value={franja.horaInicio}
                aria-invalid={errorInicio ? true : undefined}
                onChange={(event) =>
                  cambiarFranja(franja.clave, { horaInicio: event.target.value })
                }
              />
              <input
                type="time"
                aria-label={`Hora de fin de la franja ${numero}`}
                value={franja.horaFin}
                aria-invalid={errorFin ? true : undefined}
                onChange={(event) => cambiarFranja(franja.clave, { horaFin: event.target.value })}
              />
              <button
                type="button"
                className="btn"
                aria-label={`Quitar la franja ${numero}`}
                onClick={() => quitarFranja(franja.clave)}
              >
                <Trash2 size={16} aria-hidden="true" /> Quitar
              </button>
              {errorInicio && <p className="field-error">{errorInicio}</p>}
              {errorFin && <p className="field-error">{errorFin}</p>}
            </div>
          );
        })}
        {errores.franjas && <p className="field-error">{errores.franjas}</p>}
        <button type="button" className="btn" onClick={agregarFranja}>
          <Plus size={16} aria-hidden="true" /> Agregar franja
        </button>
      </fieldset>

      <fieldset className="fieldset--plano coord-form-section">
        <legend>Bloques candidatos y su orden</legend>
        <p>Selecciona los bloques disponibles y establece su prioridad por asignatura.</p>
        {valores.programaId ? (
          <SelectorCandidatos
            key={valores.programaId}
            programaId={valores.programaId}
            catalogos={catalogos}
            orden={valores.bloqueIds}
            error={errores.bloqueIds}
            onChange={(bloqueIds) => cambiar({ bloqueIds })}
          />
        ) : (
          <p>Selecciona primero un programa para ver sus bloques.</p>
        )}
      </fieldset>

      <fieldset className="fieldset--plano coord-form-section">
        <legend>Criterios</legend>
        <div className="campos-en-fila">
          <CampoEntrada
            etiqueta="Cantidad de imparticiones"
            value={valores.cantidadImparticiones}
            error={errores.cantidadImparticiones}
            onChange={(cantidadImparticiones) => cambiar({ cantidadImparticiones })}
          />
          <CampoEntrada
            etiqueta="Cobertura mínima (%)"
            value={valores.coberturaMinima}
            error={errores.coberturaMinima}
            onChange={(coberturaMinima) => cambiar({ coberturaMinima })}
          />
          <SelectField
            label="Nivel de complejidad"
            placeholder="Selecciona un nivel"
            value={valores.nivelComplejidad}
            options={NIVELES_COMPLEJIDAD}
            error={errores.nivelComplejidad}
            onChange={(nivelComplejidad) => cambiar({ nivelComplejidad })}
          />
        </div>
        <div className="campos-en-fila">
          <CampoEntrada
            etiqueta="Teoría (%)"
            value={valores.proporciones.teoria}
            error={errores["proporciones.teoria"]}
            onChange={(teoria) => cambiar({ proporciones: { ...valores.proporciones, teoria } })}
          />
          <CampoEntrada
            etiqueta="Práctica (%)"
            value={valores.proporciones.practica}
            error={errores["proporciones.practica"]}
            onChange={(practica) =>
              cambiar({ proporciones: { ...valores.proporciones, practica } })
            }
          />
          <CampoEntrada
            etiqueta="Laboratorio (%)"
            value={valores.proporciones.laboratorio}
            error={errores["proporciones.laboratorio"]}
            onChange={(laboratorio) =>
              cambiar({ proporciones: { ...valores.proporciones, laboratorio } })
            }
          />
        </div>
        {errores.proporciones && <p className="field-error">{errores.proporciones}</p>}
      </fieldset>

      {generar.state.status === "error" && <ErrorGeneracion error={generar.state.error} />}

      <div className="form-actions">
        <Link className="btn" to={horario ? `/horarios/${horario.id}` : "/horarios"}>
          Cancelar
        </Link>
        <button type="submit" className="btn btn-primary" disabled={enviando}>
          {enviando ? "Generando…" : regenerando ? "Regenerar horario" : "Generar horario"}
        </button>
      </div>
    </form>
  );
}
