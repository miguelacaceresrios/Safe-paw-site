# 1. La base de datos impide las citas cruzadas

## Contexto

Dos personas pueden pedir la misma hora en el mismo instante. Consultar si está libre y después insertar deja un hueco entre los dos pasos. Una restricción única sobre la hora de inicio tampoco alcanza: una limpieza de 90 minutos a las 9:00 choca con una consulta de las 10:00, y empiezan a horas distintas.

## Decisión

Cada cita guarda su intervalo en una columna `tstzrange`, con dos restricciones de exclusión:

```sql
exclude using gist (vet_id with =, during with &&) where (status <> 'cancelled')
exclude using gist (pet_id with =, during with &&) where (status <> 'cancelled')
```

Antes de revisar la agenda, la reserva bloquea la fila del veterinario (`select … for update`). Cerrar un horario desde el panel toma el mismo candado.

## Por qué las dos cosas

- El candado cubre lo que la restricción no ve: que la hora esté dentro de un turno y fuera de un bloqueo, que viven en otras tablas.
- La restricción cubre lo que el candado no garantiza: un error en el código, un script o alguien escribiendo en la base a mano.

## Consecuencias

- Las reservas de un mismo veterinario se atienden en fila. En una clínica no se nota.
- El proyecto depende de PostgreSQL y de la extensión `btree_gist`.
- Una cita cancelada libera la hora sin borrarse, porque la restricción la ignora.
