import { useState, type SyntheticEvent } from "react";
import {
  CRITERIOS_MAX,
  OBSERVACIONES_MAX,
  revisarHorario,
  type DatosRevision,
  type DecisionRevision,
} from "../../api/revisiones";
import { useApiMutation } from "../../api/useApiMutation";
import { ErrorMessage } from "../components/ErrorMessage";
import "./ProgramasPage.css";

interface RevisionFormProps {
  horarioId: string;
  onHecho: (decision: DecisionRevision) => void;
  onCancel: () => void;
}

type Errores = Partial<Record<"decision" | "observaciones" | "criterios", string>>;

/** Revisión del jefe: aprobar o solicitar una nueva generación con criterios en texto. */
export function RevisionForm({ horarioId, onHecho, onCancel }: RevisionFormProps) {
  const [decision, setDecision] = useState<DecisionRevision | "">("");
  const [observaciones, setObservaciones] = useState("");
  const [criterios, setCriterios] = useState("");
  const [errores, setErrores] = useState<Errores>({});
  const revisar = useApiMutation(revisarHorario);

  async function enviar(event: SyntheticEvent) {
    event.preventDefault();

    const nuevos: Errores = {};
    if (!decision) nuevos.decision = "Selecciona una decisión.";
    if (observaciones.length > OBSERVACIONES_MAX) {
      nuevos.observaciones = `Las observaciones no pueden superar ${OBSERVACIONES_MAX} caracteres.`;
    }
    if (decision === "solicitarNuevaGeneracion") {
      if (!criterios.trim()) nuevos.criterios = "Indica los criterios de la nueva generación.";
      else if (criterios.length > CRITERIOS_MAX) {
        nuevos.criterios = `Los criterios no pueden superar ${CRITERIOS_MAX} caracteres.`;
      }
    }
    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0 || !decision) return;

    const datos: DatosRevision = { decision };
    if (observaciones.trim()) datos.observaciones = observaciones.trim();
    // Con "aprobado" la API no admite criterios, así que no se envían.
    if (decision === "solicitarNuevaGeneracion") {
      datos.criteriosNuevaGeneracion = criterios.trim();
    }

    const resultado = await revisar.run(horarioId, datos);
    if (resultado.ok) onHecho(decision);
  }

  return (
    <form className="module-form" onSubmit={enviar} noValidate>
      <label>
        Decisión
        <select
          value={decision}
          onChange={(e) => setDecision(e.target.value as DecisionRevision | "")}
          aria-invalid={errores.decision ? true : undefined}
        >
          <option value="">Selecciona una decisión</option>
          <option value="aprobado">Aprobar el horario</option>
          <option value="solicitarNuevaGeneracion">Solicitar una nueva generación</option>
        </select>
      </label>
      {errores.decision && <p className="field-error">{errores.decision}</p>}

      <label>
        Observaciones (opcional)
        <textarea
          rows={3}
          value={observaciones}
          onChange={(e) => setObservaciones(e.target.value)}
          aria-invalid={errores.observaciones ? true : undefined}
        />
      </label>
      {errores.observaciones && <p className="field-error">{errores.observaciones}</p>}

      {decision === "solicitarNuevaGeneracion" && (
        <>
          <label>
            Criterios para la nueva generación
            <textarea
              rows={4}
              value={criterios}
              onChange={(e) => setCriterios(e.target.value)}
              aria-invalid={errores.criterios ? true : undefined}
            />
          </label>
          {errores.criterios && <p className="field-error">{errores.criterios}</p>}
          <p className="notice">
            El coordinador interpretará estos criterios para fijar los parámetros del nuevo horario.
            El sistema no los interpreta.
          </p>
        </>
      )}

      {revisar.state.status === "error" && <ErrorMessage error={revisar.state.error} />}

      <div className="form-actions">
        <button type="button" className="btn" onClick={onCancel}>
          Cancelar
        </button>
        <button
          type="submit"
          className="btn btn-primary"
          disabled={revisar.state.status === "loading"}
        >
          {revisar.state.status === "loading" ? "Guardando…" : "Registrar revisión"}
        </button>
      </div>
    </form>
  );
}
