import { useState, type FormEvent } from "react";
import { crearCuenta, type CuentaCreada } from "../../api/cuentas";
import { useApiMutation } from "../../api/useApiMutation";
import { BuscadorSelect } from "../components/BuscadorSelect";
import { ErrorMessage } from "../components/ErrorMessage";
import { buscarPersonas } from "./CuentaBusquedas";
import "./ProgramasPage.css";

type Errores = Partial<Record<"personaId" | "usuario" | "contrasena", string>>;

interface CuentaNuevaFormProps {
  onCreada: (cuenta: CuentaCreada) => void;
}

/** Formulario para crear la cuenta de una persona ya registrada. */
export function CuentaNuevaForm({ onCreada }: CuentaNuevaFormProps) {
  const [personaId, setPersonaId] = useState("");
  const [usuario, setUsuario] = useState("");
  const [contrasena, setContrasena] = useState("");
  const [errores, setErrores] = useState<Errores>({});
  const crear = useApiMutation(crearCuenta);

  async function enviar(event: FormEvent) {
    event.preventDefault();

    const nuevos: Errores = {};
    if (!personaId) nuevos.personaId = "Selecciona una persona.";
    if (!usuario.trim()) nuevos.usuario = "El usuario es obligatorio.";
    if (!contrasena) nuevos.contrasena = "La contraseña es obligatoria.";
    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0) return;

    const resultado = await crear.run({ personaId, usuario: usuario.trim(), contrasena });
    // La contraseña no se conserva en pantalla tras enviar.
    setContrasena("");
    if (resultado.ok) {
      setPersonaId("");
      setUsuario("");
      onCreada(resultado.data);
    }
  }

  return (
    <form
      className="module-form card form-card"
      aria-label="Vincular cuenta a una persona"
      onSubmit={enviar}
      noValidate
    >
      <BuscadorSelect
        label="Persona"
        searchLabel="Buscar persona"
        placeholder="Selecciona una persona"
        value={personaId}
        onChange={setPersonaId}
        buscar={buscarPersonas}
        error={errores.personaId}
      />

      <label>
        Usuario
        <input
          value={usuario}
          autoComplete="off"
          onChange={(e) => setUsuario(e.target.value)}
          aria-invalid={errores.usuario ? true : undefined}
        />
      </label>
      {errores.usuario && <p className="field-error">{errores.usuario}</p>}

      <label>
        Contraseña inicial
        <input
          type="password"
          value={contrasena}
          autoComplete="new-password"
          onChange={(e) => setContrasena(e.target.value)}
          aria-invalid={errores.contrasena ? true : undefined}
        />
      </label>
      {errores.contrasena && <p className="field-error">{errores.contrasena}</p>}

      <p className="notice">
        Comunica la contraseña al usuario por un medio fuera del sistema. No se vuelve a mostrar.
      </p>

      {crear.state.status === "error" && <ErrorMessage error={crear.state.error} />}

      <div className="form-actions">
        <button
          type="submit"
          className="btn btn-primary"
          disabled={crear.state.status === "loading"}
        >
          {crear.state.status === "loading" ? "Creando…" : "Crear cuenta"}
        </button>
      </div>
    </form>
  );
}
