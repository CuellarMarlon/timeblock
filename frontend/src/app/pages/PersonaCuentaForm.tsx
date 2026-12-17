import { useState, type FormEvent } from "react";
import { crearPersonaConCuenta, type PersonaConCuenta } from "../../api/cuentas";
import type { Perfil, TipoPerfil } from "../../api/persons";
import { useApiMutation } from "../../api/useApiMutation";
import { BuscadorSelect } from "../components/BuscadorSelect";
import { ErrorMessage } from "../components/ErrorMessage";
import { buscarCoordinadores } from "./CuentaBusquedas";
import { TIPO_LABEL } from "./personaLabels";
import "./ProgramasPage.css";

type Errores = Partial<
  Record<
    | "nombre"
    | "tipo"
    | "edad"
    | "grupo"
    | "coordinadorId"
    | "especialidad"
    | "usuario"
    | "contrasena",
    string
  >
>;

const TIPOS: TipoPerfil[] = ["estudiante", "coordinador", "jefeDepartamento"];

interface PersonaCuentaFormProps {
  onCreada: (resultado: PersonaConCuenta) => void;
}

/**
 * Crea una persona con su perfil y su cuenta en un único envío. La API lo guarda
 * de forma atómica: si algo falla, no se crea nada.
 */
export function PersonaCuentaForm({ onCreada }: PersonaCuentaFormProps) {
  const [nombre, setNombre] = useState("");
  const [tipo, setTipo] = useState<TipoPerfil | "">("");
  const [edad, setEdad] = useState("");
  const [grupo, setGrupo] = useState("");
  const [coordinadorId, setCoordinadorId] = useState("");
  const [especialidad, setEspecialidad] = useState("");
  const [usuario, setUsuario] = useState("");
  const [contrasena, setContrasena] = useState("");
  const [errores, setErrores] = useState<Errores>({});
  const crear = useApiMutation(crearPersonaConCuenta);

  async function enviar(event: FormEvent) {
    event.preventDefault();

    const nuevos: Errores = {};
    if (!nombre.trim()) nuevos.nombre = "El nombre es obligatorio.";
    if (!tipo) nuevos.tipo = "Selecciona un perfil.";
    if (!usuario.trim()) nuevos.usuario = "El usuario es obligatorio.";
    if (!contrasena) nuevos.contrasena = "La contraseña es obligatoria.";

    let perfil: Perfil | null = null;
    if (tipo === "estudiante") {
      const edadNumero = Number(edad);
      if (!Number.isInteger(edadNumero) || edadNumero <= 0) {
        nuevos.edad = "La edad debe ser un número entero mayor que cero.";
      }
      if (!grupo.trim()) nuevos.grupo = "El grupo es obligatorio.";
      if (!coordinadorId) nuevos.coordinadorId = "Selecciona un coordinador.";
      perfil = { tipo, edad: edadNumero, grupo: grupo.trim(), coordinadorId };
    } else if (tipo === "coordinador") {
      if (!especialidad.trim()) nuevos.especialidad = "La especialidad es obligatoria.";
      perfil = { tipo, especialidad: especialidad.trim() };
    } else if (tipo === "jefeDepartamento") {
      perfil = { tipo };
    }

    setErrores(nuevos);
    if (Object.keys(nuevos).length > 0 || !perfil) return;

    const resultado = await crear.run({
      persona: { nombre: nombre.trim(), perfil },
      usuario: usuario.trim(),
      contrasena,
    });
    // La contraseña no se conserva en pantalla tras enviar.
    setContrasena("");
    if (resultado.ok) {
      setNombre("");
      setTipo("");
      setEdad("");
      setGrupo("");
      setCoordinadorId("");
      setEspecialidad("");
      setUsuario("");
      onCreada(resultado.data);
    }
  }

  return (
    <form
      className="module-form card form-card"
      aria-label="Crear persona y cuenta"
      onSubmit={enviar}
      noValidate
    >
      <label>
        Nombre
        <input
          value={nombre}
          onChange={(e) => setNombre(e.target.value)}
          aria-invalid={errores.nombre ? true : undefined}
        />
      </label>
      {errores.nombre && <p className="field-error">{errores.nombre}</p>}

      <label>
        Perfil
        <select
          value={tipo}
          onChange={(e) => {
            setTipo(e.target.value as TipoPerfil | "");
            setErrores({});
          }}
          aria-invalid={errores.tipo ? true : undefined}
        >
          <option value="">Selecciona un perfil</option>
          {TIPOS.map((t) => (
            <option key={t} value={t}>
              {TIPO_LABEL[t]}
            </option>
          ))}
        </select>
      </label>
      {errores.tipo && <p className="field-error">{errores.tipo}</p>}

      {tipo === "estudiante" && (
        <>
          <label>
            Edad
            <input
              type="number"
              min={1}
              value={edad}
              onChange={(e) => setEdad(e.target.value)}
              aria-invalid={errores.edad ? true : undefined}
            />
          </label>
          {errores.edad && <p className="field-error">{errores.edad}</p>}

          <label>
            Grupo
            <input
              value={grupo}
              onChange={(e) => setGrupo(e.target.value)}
              aria-invalid={errores.grupo ? true : undefined}
            />
          </label>
          {errores.grupo && <p className="field-error">{errores.grupo}</p>}

          <BuscadorSelect
            label="Coordinador asignado"
            searchLabel="Buscar coordinador"
            placeholder="Selecciona un coordinador"
            value={coordinadorId}
            onChange={setCoordinadorId}
            buscar={buscarCoordinadores}
            error={errores.coordinadorId}
          />
        </>
      )}

      {tipo === "coordinador" && (
        <>
          <label>
            Especialidad
            <input
              value={especialidad}
              onChange={(e) => setEspecialidad(e.target.value)}
              aria-invalid={errores.especialidad ? true : undefined}
            />
          </label>
          {errores.especialidad && <p className="field-error">{errores.especialidad}</p>}
        </>
      )}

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
          {crear.state.status === "loading" ? "Creando…" : "Crear persona y cuenta"}
        </button>
      </div>
    </form>
  );
}
