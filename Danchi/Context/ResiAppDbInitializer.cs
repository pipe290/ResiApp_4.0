using System.Data.Entity;

namespace ResiApp.Context
{
    /// <summary>
    /// Aplica las migraciones de esquema pendientes via SQL directo.
    /// Cada bloque es idempotente: usa IF NOT EXISTS / IF EXISTS para no romper
    /// una base de datos que ya tenga las columnas/tablas correctas.
    /// </summary>
    public class ResiAppDbInitializer : IDatabaseInitializer<ResiAppDBContext>
    {
        public void InitializeDatabase(ResiAppDBContext context)
        {
            // ── 1. Crear tabla ZonasComunes si no existe ──────────────────────────
            context.Database.ExecuteSqlCommand(
                TransactionalBehavior.DoNotEnsureTransaction,
                @"IF NOT EXISTS (
                      SELECT 1 FROM sys.objects
                      WHERE object_id = OBJECT_ID(N'dbo.ZonasComunes') AND type = 'U'
                  )
                  BEGIN
                      CREATE TABLE dbo.ZonasComunes (
                          IdZonaComun         INT           IDENTITY(1,1) NOT NULL
                              CONSTRAINT PK_ZonasComunes PRIMARY KEY,
                          Nombre              NVARCHAR(100) NOT NULL,
                          Descripcion         NVARCHAR(500) NULL,
                          Capacidad           INT           NOT NULL DEFAULT (50),
                          Activo              BIT           NOT NULL DEFAULT (1),
                          FechaCreacion       DATETIME      NOT NULL DEFAULT (GETDATE()),
                          UsuarioCreacion     INT           NOT NULL DEFAULT (1),
                          FechaModificacion   DATETIME      NULL,
                          UsuarioModificacion INT           NULL
                      )
                      -- Zona por defecto para reservas existentes
                      INSERT INTO dbo.ZonasComunes
                          (Nombre, Descripcion, Capacidad, Activo, FechaCreacion, UsuarioCreacion)
                      VALUES
                          (N'General', N'Zona creada automáticamente', 50, 1, GETDATE(), 1)
                  END");

            // ── 2. Agregar columna Estado a Reservas si no existe ─────────────────
            context.Database.ExecuteSqlCommand(
                TransactionalBehavior.DoNotEnsureTransaction,
                @"IF NOT EXISTS (
                      SELECT 1 FROM sys.columns
                      WHERE object_id = OBJECT_ID(N'dbo.Reservas') AND name = N'Estado'
                  )
                  ALTER TABLE dbo.Reservas
                      ADD Estado NVARCHAR(20) NOT NULL DEFAULT (N'Aprobada')");

            // ── 3. Agregar columna IdZonaComun + FK a Reservas si no existe ───────
            // Usa como DEFAULT el primer IdZonaComun de la tabla (evita FK violation)
            context.Database.ExecuteSqlCommand(
                TransactionalBehavior.DoNotEnsureTransaction,
                @"IF NOT EXISTS (
                      SELECT 1 FROM sys.columns
                      WHERE object_id = OBJECT_ID(N'dbo.Reservas') AND name = N'IdZonaComun'
                  )
                  BEGIN
                      DECLARE @defId INT =
                          (SELECT TOP 1 IdZonaComun FROM dbo.ZonasComunes ORDER BY IdZonaComun)

                      EXEC('ALTER TABLE dbo.Reservas ADD IdZonaComun INT NOT NULL DEFAULT('
                           + @defId + ')')

                      IF NOT EXISTS (
                          SELECT 1 FROM sys.foreign_keys
                          WHERE name = N'FK_Reservas_ZonasComunes'
                      )
                      EXEC('ALTER TABLE dbo.Reservas ADD CONSTRAINT FK_Reservas_ZonasComunes
                            FOREIGN KEY (IdZonaComun)
                            REFERENCES dbo.ZonasComunes(IdZonaComun)')
                  END");

            // ── 4. Crear tabla TokensRecuperacion si no existe ───────────────────
            context.Database.ExecuteSqlCommand(
                TransactionalBehavior.DoNotEnsureTransaction,
                @"IF NOT EXISTS (
                      SELECT 1 FROM sys.objects
                      WHERE object_id = OBJECT_ID(N'dbo.TokensRecuperacion') AND type = 'U'
                  )
                  CREATE TABLE dbo.TokensRecuperacion (
                      IdToken         INT           IDENTITY(1,1) NOT NULL
                          CONSTRAINT PK_TokensRecuperacion PRIMARY KEY,
                      IdUsuario       INT           NOT NULL,
                      Token           NVARCHAR(100) NOT NULL,
                      FechaExpiracion DATETIME      NOT NULL,
                      Usado           BIT           NOT NULL DEFAULT (0),
                      CONSTRAINT FK_Tokens_Usuarios FOREIGN KEY (IdUsuario)
                          REFERENCES dbo.Usuarios(IdUsuario)
                  )");

            // ── 5. Eliminar columna Zona antigua si todavía existe ────────────────
            context.Database.ExecuteSqlCommand(
                TransactionalBehavior.DoNotEnsureTransaction,
                @"IF EXISTS (
                      SELECT 1 FROM sys.columns
                      WHERE object_id = OBJECT_ID(N'dbo.Reservas') AND name = N'Zona'
                  )
                  BEGIN
                      -- Eliminar constraint DEFAULT de Zona si existe
                      DECLARE @cname NVARCHAR(200)
                      SELECT @cname = dc.name
                      FROM   sys.default_constraints dc
                      JOIN   sys.columns c
                          ON dc.parent_object_id = c.object_id
                         AND dc.parent_column_id = c.column_id
                      WHERE  c.object_id = OBJECT_ID(N'dbo.Reservas')
                        AND  c.name = N'Zona'
                      IF @cname IS NOT NULL
                          EXEC('ALTER TABLE dbo.Reservas DROP CONSTRAINT ' + @cname)

                      ALTER TABLE dbo.Reservas DROP COLUMN Zona
                  END");
        }
    }
}
