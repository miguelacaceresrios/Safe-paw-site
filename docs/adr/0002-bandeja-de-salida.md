# 2. Los correos salen de una bandeja en la base

## Contexto

Si el correo se envía dentro de la reserva y el servidor de correo falla, hay que elegir entre perder la cita o perder el aviso. Si se envía antes de confirmar la transacción, puede llegar el aviso de una cita que nunca se guardó.

## Decisión

La reserva escribe el correo en la tabla `outbox`, en la misma transacción que la cita. Un proceso en segundo plano toma los pendientes con `for update skip locked`, los envía y los marca. Si falla, reintenta con más espera cada vez, hasta ocho veces.

El recordatorio usa la misma tabla con la fecha de envío un día antes. Cancelar la cita lo borra en la misma transacción.

## Consecuencias

- Varios servidores pueden compartir la cola sin tomar el mismo correo a la vez.
- La entrega es «al menos una vez»: si el servidor se apaga entre enviar y marcar, ese correo se repite. Un aviso doble es mejor que ninguno.
- Mientras un recordatorio espera, su texto guarda el enlace de la cita. Se borra al enviarlo.
- Después de ocho fallos el correo queda en la tabla con su último error, y hoy nadie lo ve en el panel.
