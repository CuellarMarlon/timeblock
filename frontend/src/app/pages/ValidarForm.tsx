import { useState, type SyntheticEvent } from "react";
import { validarHorario } from "../../api/horarios";
import { useApiMutation } from "../../api/useApiMutation";
import { ErrorMessage } from "../components/ErrorMessage";
import "./ProgramasPage.css";

interface ValidarFormProps {
  horarioId: string;
  onHecho: () => void;
  onCancel: () => void;
}

/** Validación de un horario pendiente, con observaciones opcionales. */
export function ValidarForm({ horarioId, onHecho, onCancel }: ValidarFormProps) {
  const [observaciones, setObservaciones] = useState("");
  const validar = useApiMutation(validarHorario);

  async function enviar(event: SyntheticEvent) {
    event.preventDefault();
    const resultado = await validar.run(horarioId, observaciones.trim() || null);
    if (resultado.ok) onHecho();
  }

  return (
    <form className="module-form" onSubmit={enviar} noValidate>
      <p>
        Se registrará tu validación con la autorización vigente para este programa y el horario
        pasará a revisión del jefe de departamento. Luego ya no se podrá modificar.
      </p>

      <label>
        Observaciones (opcional)
        <textarea
          rows={4}
          value={observaciones}
          onChange={(e) => setObservaciones(e.target.value)}
        />
      </label>

      {validar.state.status === "error" && <ErrorMessage error={validar.state.error} />}

      <div className="form-actions">
        <button type="button" className="btn" onClick={onCancel}>
          Cancelar
        </button>
        <button
          type="submit"
          className="btn btn-primary"
          disabled={validar.state.status === "loading"}
        >
          {validar.state.status === "loading" ? "Validando…" : "Validar horario"}
        </button>
      </div>
    </form>
  );
}
