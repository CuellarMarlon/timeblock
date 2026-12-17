using Timeblock.Domain.Common;

namespace Timeblock.Domain.Cuentas;

/// <summary>
/// Datos de acceso de una persona o de la cuenta administrativa independiente.
/// La contraseña se recibe ya convertida en un hash por la capa correspondiente.
/// </summary>
public sealed class Cuenta
{
    private Cuenta(Guid id, string usuario, string hashContrasena, Guid? personaId)
    {
        Id = id;
        Usuario = usuario;
        HashContrasena = hashContrasena;
        PersonaId = personaId;
        VersionSeguridad = Guid.NewGuid();
    }

    public Guid Id { get; }

    public string Usuario { get; }

    public string HashContrasena { get; private set; }

    public Guid? PersonaId { get; }

    public bool EsAdministradora => PersonaId is null;

    public bool Activa { get; private set; } = true;

    /// <summary>
    /// Cambia al modificar la contraseña o el estado. Una sesión futura podrá
    /// comparar su versión con la actual para detectar que dejó de ser válida.
    /// </summary>
    public Guid VersionSeguridad { get; private set; }

    public static Cuenta CrearAdministradora(Guid id, string usuario, string hashContrasena) =>
        Crear(id, usuario, hashContrasena, null);

    public static Cuenta CrearParaPersona(
        Guid id,
        string usuario,
        string hashContrasena,
        Guid personaId) =>
        Crear(id, usuario, hashContrasena, Guard.IdValido(personaId, "personaId"));

    public void CambiarHashContrasena(string hashContrasena)
    {
        HashContrasena = Guard.Requerido(hashContrasena, "hashContrasena");
        VersionSeguridad = Guid.NewGuid();
    }

    public void CambiarEstado(bool activa)
    {
        if (Activa == activa)
        {
            return;
        }

        Activa = activa;
        VersionSeguridad = Guid.NewGuid();
    }

    private static Cuenta Crear(Guid id, string usuario, string hashContrasena, Guid? personaId) =>
        new(
            Guard.IdValido(id, "cuentaId"),
            Guard.Requerido(usuario, "usuario"),
            Guard.Requerido(hashContrasena, "hashContrasena"),
            personaId);
}
