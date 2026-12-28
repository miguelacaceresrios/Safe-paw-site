using Dapper;
using Npgsql;

namespace SafePaw.Web.Data;

/// <summary>Clínica ficticia para probar el sistema. Solo se carga con Demo:Seed y con la base vacía.</summary>
internal static class DemoData
{
    public static async Task SeedAsync(NpgsqlDataSource db)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        if (await connection.ExecuteScalarAsync<bool>("select exists (select 1 from vets)", transaction: transaction))
        {
            return;
        }

        await connection.ExecuteAsync("""
            insert into services (name, description, duration_minutes) values
              ('Consulta general', 'Revisión completa, peso y plan de cuidados.', 30),
              ('Vacunación', 'Aplicación de vacunas y actualización del carné.', 30),
              ('Control de cachorros', 'Crecimiento, alimentación y desparasitación.', 45),
              ('Limpieza dental', 'Valoración y limpieza con el equipo de odontología.', 90);

            insert into vets (name, specialty) values
              ('Laura Medina', 'Medicina general'),
              ('Andrés Rojas', 'Odontología'),
              ('Camila Torres', 'Cachorros y gatitos');

            insert into shifts (vet_id, weekday, start_minute, end_minute)
            select v.id, day, part.start_minute, part.end_minute
            from vets v
            cross join generate_series(1, 5) as day
            cross join (values (480, 720), (840, 1080)) as part (start_minute, end_minute);

            insert into shifts (vet_id, weekday, start_minute, end_minute)
            select id, 6, 480, 720 from vets where name = 'Laura Medina';
            """, transaction: transaction);

        await transaction.CommitAsync();
    }
}
