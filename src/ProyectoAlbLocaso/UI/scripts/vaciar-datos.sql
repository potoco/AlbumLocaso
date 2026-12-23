-- SQL Server. Ejecutar en la base de datos de esta aplicación.
-- Por defecto solo muestra los resultados y revierte los DELETE.
-- Cambiar a 1 únicamente cuando se quiera confirmar el vaciado.
DECLARE @Aplicar bit = 0;

SET XACT_ABORT ON;

-- Detecta relaciones agregadas fuera de las migraciones revisadas. Si las hay,
-- hay que incorporarlas al orden antes de ejecutar el borrado.
SELECT fk.name AS Restriccion,
       OBJECT_SCHEMA_NAME(fk.parent_object_id) + '.' + OBJECT_NAME(fk.parent_object_id) AS TablaHija,
       OBJECT_SCHEMA_NAME(fk.referenced_object_id) + '.' + OBJECT_NAME(fk.referenced_object_id) AS TablaPadre
FROM sys.foreign_keys AS fk
WHERE fk.referenced_object_id IN (
    OBJECT_ID('dbo.Albums'), OBJECT_ID('dbo.CloudConnections'),
    OBJECT_ID('dbo.AspNetRoleClaims'), OBJECT_ID('dbo.AspNetUserClaims'),
    OBJECT_ID('dbo.AspNetUserLogins'), OBJECT_ID('dbo.AspNetUserRoles'),
    OBJECT_ID('dbo.AspNetUserTokens'), OBJECT_ID('dbo.AspNetRoles'),
    OBJECT_ID('dbo.AspNetUsers'))
  AND fk.name NOT IN (
    'FK_Albums_AspNetUsers_UserId',
    'FK_CloudConnections_AspNetUsers_UserId',
    'FK_AspNetRoleClaims_AspNetRoles_RoleId',
    'FK_AspNetUserClaims_AspNetUsers_UserId',
    'FK_AspNetUserLogins_AspNetUsers_UserId',
    'FK_AspNetUserRoles_AspNetRoles_RoleId',
    'FK_AspNetUserRoles_AspNetUsers_UserId',
    'FK_AspNetUserTokens_AspNetUsers_UserId');

IF @@ROWCOUNT > 0
    THROW 50001, 'Hay claves foraneas adicionales. Revisar el resultado anterior antes de borrar.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    SELECT 'Antes' AS Estado, 'Albums' AS Tabla, COUNT_BIG(*) AS Filas FROM dbo.Albums
    UNION ALL SELECT 'Antes', 'CloudConnections', COUNT_BIG(*) FROM dbo.CloudConnections
    UNION ALL SELECT 'Antes', 'AspNetRoleClaims', COUNT_BIG(*) FROM dbo.AspNetRoleClaims
    UNION ALL SELECT 'Antes', 'AspNetUserClaims', COUNT_BIG(*) FROM dbo.AspNetUserClaims
    UNION ALL SELECT 'Antes', 'AspNetUserLogins', COUNT_BIG(*) FROM dbo.AspNetUserLogins
    UNION ALL SELECT 'Antes', 'AspNetUserRoles', COUNT_BIG(*) FROM dbo.AspNetUserRoles
    UNION ALL SELECT 'Antes', 'AspNetUserTokens', COUNT_BIG(*) FROM dbo.AspNetUserTokens
    UNION ALL SELECT 'Antes', 'AspNetRoles', COUNT_BIG(*) FROM dbo.AspNetRoles
    UNION ALL SELECT 'Antes', 'AspNetUsers', COUNT_BIG(*) FROM dbo.AspNetUsers;

    -- Hijas directas de AspNetUsers (RESTRICT / NO ACTION).
    DELETE FROM dbo.Albums;
    DELETE FROM dbo.CloudConnections;

    -- Tablas de Identity: borrar explícitamente las hijas antes que sus padres.
    DELETE FROM dbo.AspNetRoleClaims;
    DELETE FROM dbo.AspNetUserClaims;
    DELETE FROM dbo.AspNetUserLogins;
    DELETE FROM dbo.AspNetUserRoles;
    DELETE FROM dbo.AspNetUserTokens;

    DELETE FROM dbo.AspNetRoles;
    DELETE FROM dbo.AspNetUsers;

    SELECT 'Despues' AS Estado, 'Albums' AS Tabla, COUNT_BIG(*) AS Filas FROM dbo.Albums
    UNION ALL SELECT 'Despues', 'CloudConnections', COUNT_BIG(*) FROM dbo.CloudConnections
    UNION ALL SELECT 'Despues', 'AspNetRoleClaims', COUNT_BIG(*) FROM dbo.AspNetRoleClaims
    UNION ALL SELECT 'Despues', 'AspNetUserClaims', COUNT_BIG(*) FROM dbo.AspNetUserClaims
    UNION ALL SELECT 'Despues', 'AspNetUserLogins', COUNT_BIG(*) FROM dbo.AspNetUserLogins
    UNION ALL SELECT 'Despues', 'AspNetUserRoles', COUNT_BIG(*) FROM dbo.AspNetUserRoles
    UNION ALL SELECT 'Despues', 'AspNetUserTokens', COUNT_BIG(*) FROM dbo.AspNetUserTokens
    UNION ALL SELECT 'Despues', 'AspNetRoles', COUNT_BIG(*) FROM dbo.AspNetRoles
    UNION ALL SELECT 'Despues', 'AspNetUsers', COUNT_BIG(*) FROM dbo.AspNetUsers;

    IF @Aplicar = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT 'Borrado confirmado.';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT 'Simulacion completada: datos restaurados por ROLLBACK.';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
