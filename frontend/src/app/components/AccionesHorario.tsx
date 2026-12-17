import { useState } from "react";
import {
  cancelarHorario,
  devolverACorreccion,
  enviarAValidacion,
  type Horario,
} from "../../api/horarios";
import type { Sesion } from "../../api/sesion";
import { useApiMutation } from "../../api/useApiMutation";
import { RevisionForm } from "../pages/RevisionForm";
import { ValidarForm } from "../pages/ValidarForm";
import { ErrorMessage } from "./ErrorMessage";
import { Modal } from "./Modal";

type Dialogo = "validar" | "revisar" | "cancelar";

interface AccionesHorarioProps {
  horario: Horario;
  sesion: Sesion;
  /** Se llama tras una acción correcta, con el aviso a mostrar. */
  onHecho: (aviso: string) => void;
}

/**
 * Acciones de validación y revisión según el perfil y el estado del horario.
 * Solo refleja lo permitido: la API comprueba autoría, autorización y estado.
 */
export function AccionesHorario({ horario, sesion, onHecho }: AccionesHorarioProps) {
  const enviar = useApiMutation(enviarAValidacion);
  const devolver = useApiMutation(devolverACorreccion);
  const cancelar = useApiMutation(cancelarHorario);
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);

  const esCoordinador = sesion.rol === "coordinador";
  const esCreador = esCoordinador && sesion.personaId === horario.coordinadorId;
  const esJefe = sesion.rol === "jefeDepartamento";

  const puedeEnviar = esCreador && horario.estado === "generado";
  const puedeDevolver = esCreador && horario.estado === "pendienteValidacion";
  const puedeCancelar =
    esCreador && (horario.estado === "generado" || horario.estado === "pendienteValidacion");
  const puedeValidar = esCoordinador && horario.estado === "pendienteValidacion";
  const puedeRevisar = esJefe && horario.estado === "enRevision";

  if (!puedeEnviar && !puedeDevolver && !puedeCancelar && !puedeValidar && !puedeRevisar) {
    return null;
  }

  const fallo = [enviar.state, devolver.state, cancelar.state].find((s) => s.status === "error");

  async function enviarHorario() {
    const resultado = await enviar.run(horario.id);
    if (resultado.ok) onHecho("Horario enviado a validación.");
  }

  async function devolverHorario() {
    const resultado = await devolver.run(horario.id);
    if (resultado.ok) onHecho("Horario devuelto a corrección.");
  }

  async function cancelarElHorario() {
    const resultado = await cancelar.run(horario.id);
    setDialogo(null);
    if (resultado.ok) onHecho("Horario cancelado.");
  }

  return (
    <section className="module-panel" aria-label="Acciones del horario">
      <div className="header-actions">
        {puedeEnviar && (
          <button
            type="button"
            className="btn btn-primary"
            onClick={enviarHorario}
            disabled={enviar.state.status === "loading"}
          >
            Enviar a validación
          </button>
        )}
        {puedeDevolver && (
          <button
            type="button"
            className="btn"
            onClick={devolverHorario}
            disabled={devolver.state.status === "loading"}
          >
            Devolver a corrección
          </button>
        )}
        {puedeValidar && (
          <button type="button" className="btn btn-primary" onClick={() => setDialogo("validar")}>
            Validar horario
          </button>
        )}
        {puedeRevisar && (
          <button type="button" className="btn btn-primary" onClick={() => setDialogo("revisar")}>
            Revisar horario
          </button>
        )}
        {puedeCancelar && (
          <button type="button" className="btn" onClick={() => setDialogo("cancelar")}>
            Cancelar horario
          </button>
        )}
      </div>

      {fallo?.status === "error" && <ErrorMessage error={fallo.error} />}

      {dialogo === "validar" && (
        <Modal title="Validar horario" onClose={() => setDialogo(null)}>
          <ValidarForm
            horarioId={horario.id}
            onHecho={() => {
              setDialogo(null);
              onHecho("Horario validado. Pasa a revisión del jefe de departamento.");
            }}
            onCancel={() => setDialogo(null)}
          />
        </Modal>
      )}

      {dialogo === "revisar" && (
        <Modal title="Revisar horario" onClose={() => setDialogo(null)}>
          <RevisionForm
            horarioId={horario.id}
            onHecho={(decision) => {
              setDialogo(null);
              onHecho(
                decision === "aprobado"
                  ? "Horario aprobado."
                  : "Se solicitó una nueva generación del horario.",
              );
            }}
            onCancel={() => setDialogo(null)}
          />
        </Modal>
      )}

      {dialogo === "cancelar" && (
        <Modal title="Cancelar horario" onClose={() => setDialogo(null)}>
          <p>Un horario cancelado no continúa el flujo. ¿Quieres cancelarlo?</p>
          <div className="form-actions">
            <button type="button" className="btn" onClick={() => setDialogo(null)}>
              No, volver
            </button>
            <button
              type="button"
              className="btn btn-primary"
              onClick={cancelarElHorario}
              disabled={cancelar.state.status === "loading"}
            >
              Sí, cancelar horario
            </button>
          </div>
        </Modal>
      )}
    </section>
  );
}
