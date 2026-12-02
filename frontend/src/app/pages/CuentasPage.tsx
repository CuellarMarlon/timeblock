import { useId, useState, type FormEvent } from "react";
import { RequiereAdministrador } from "../components/RequiereAdministrador";
import { SuccessMessage } from "../components/SuccessMessage";
import { CuentaGestion } from "./CuentaGestion";
import { CuentaNuevaForm } from "./CuentaNuevaForm";
import "./ProgramasPage.css";

/** Panel de administración de cuentas (solo administrador). */
export function CuentasPage() {
  const headingId = useId();
  const [cuentaId, setCuentaId] = useState<string | null>(null);
  const [buscado, setBuscado] = useState("");
  const [aviso, setAviso] = useState<string | null>(null);

  function consultar(event: FormEvent) {
    event.preventDefault();
    setAviso(null);
    setCuentaId(buscado.trim() || null);
  }

  return (
    <section className="module" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Cuentas</h1>
          <p>Crea cuentas para las personas registradas y administra su acceso.</p>
        </div>
      </header>

      <RequiereAdministrador>
        {aviso && <SuccessMessage message={aviso} />}

        <CuentaNuevaForm
          onCreada={(cuenta) => {
            setAviso(`Cuenta «${cuenta.usuario}» creada correctamente.`);
            setCuentaId(cuenta.id);
          }}
        />

        <section className="module-panel" aria-labelledby="cuenta-buscar-titulo">
          <h2 id="cuenta-buscar-titulo">Consultar una cuenta</h2>
          <form className="filters" onSubmit={consultar} aria-label="Consultar cuenta">
            <input
              type="text"
              aria-label="Identificador de la cuenta"
              placeholder="Identificador de la cuenta"
              value={buscado}
              onChange={(e) => setBuscado(e.target.value)}
            />
            <button type="submit" className="btn">
              Consultar
            </button>
          </form>
        </section>

        {cuentaId && <CuentaGestion key={cuentaId} cuentaId={cuentaId} />}
      </RequiereAdministrador>
    </section>
  );
}
