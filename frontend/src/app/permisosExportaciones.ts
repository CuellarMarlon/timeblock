import type { Rol } from "../api/sesion";
import type { RecursoExportable } from "../api/exportaciones";

const PERMISOS: Record<RecursoExportable, readonly Rol[]> = {
  personas: ["administrador", "coordinador", "jefeDepartamento"],
  cuentas: ["administrador"],
  programas: ["administrador", "coordinador", "jefeDepartamento"],
  asignaturas: ["administrador", "coordinador", "jefeDepartamento"],
  aulas: ["administrador", "coordinador", "jefeDepartamento", "estudiante"],
  matriculas: ["administrador", "coordinador", "estudiante"],
};

export function puedeExportarListado(rol: Rol, recurso: RecursoExportable): boolean {
  return PERMISOS[recurso].includes(rol);
}

export function puedeConsultarReportes(rol: Rol): boolean {
  return rol === "coordinador" || rol === "jefeDepartamento";
}
