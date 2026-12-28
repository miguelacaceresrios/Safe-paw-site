# Safe Paw

Citas en línea para una clínica veterinaria, con el panel que usa el personal para atenderlas. ASP.NET Core 10 y PostgreSQL.

[![CI](https://github.com/miguelacaceresrios/Safe-paw-site/actions/workflows/ci.yml/badge.svg)](https://github.com/miguelacaceresrios/Safe-paw-site/actions/workflows/ci.yml)

![Página de inicio con la próxima hora libre de cada veterinario](docs/inicio.webp)

## Qué hace

**Para quien reserva**
- Ve solo las horas donde cabe el servicio completo y reserva sin crear una cuenta.
- Recibe la confirmación por correo y un recordatorio un día antes.
- Consulta o cancela la cita desde un enlace privado.

**Para el personal**
- Agenda del día: atender, marcar inasistencia, cancelar y dejar notas de la visita.
- Turnos semanales y bloqueos por vacaciones o reuniones.
- Historial de cada mascota.
- Equipo y servicios.

| Reservar | Agenda |
| --- | --- |
| ![Selección de hora y datos de la mascota](docs/reservar.webp) | ![Agenda del día en el panel](docs/agenda.webp) |

## Ejecutar

Solo necesitas Docker.

```bash
cp .env.example .env     # completa las tres variables
docker compose up --build
```

- Sitio: http://localhost:8080
- Panel: http://localhost:8080/panel, con el correo y la contraseña que pusiste en `.env`
- Correos: http://localhost:8025. Se quedan ahí, no le llegan a nadie.

La primera vez se carga una clínica ficticia para probar. Para empezar vacío, quita `Demo__Seed` de `docker-compose.yml`.

## Lo difícil

**Dos personas quieren la misma hora.** Las reservas de un veterinario pasan de a una y, además, PostgreSQL rechaza cualquier cruce con una restricción de exclusión. Si el código fallara, la base seguiría sin aceptar dos citas encimadas. Una prueba lanza 20 reservas simultáneas y comprueba que solo entra una. [Más detalle](docs/adr/0001-citas-sin-cruces.md).

**El servidor de correo se cae.** El correo se guarda en la misma transacción que la cita y se envía después, con reintentos. Nunca hay una cita sin su aviso pendiente, ni un aviso de una cita que no existe. [Más detalle](docs/adr/0002-bandeja-de-salida.md).

**La hora de la clínica no es la del servidor.** Todo se guarda en UTC y los turnos se interpretan en la zona de la clínica, incluidos los días en que cambia el reloj.

**Un enlace en lugar de una cuenta.** El enlace lleva 256 bits al azar. En la tabla de citas solo queda su huella, y el texto del correo se borra después de enviarlo.

## Estructura

```
src/SafePaw.Core     Reglas de la agenda. C# puro, sin base de datos ni web.
src/SafePaw.Web      Páginas Razor, SQL con Dapper, correos y migraciones.
tests/               11 pruebas del núcleo y 31 contra un PostgreSQL real.
```

El sitio no usa JavaScript: son formularios HTML, y la política de seguridad de contenido bloquea cualquier script.

## Pruebas

```bash
dotnet test tests/SafePaw.Core.Tests
dotnet test tests/SafePaw.IntegrationTests   # necesita Docker
```

## Límites actuales

- Reservar no verifica que el correo sea de quien lo escribe. Se compensa con un máximo de cinco citas pendientes por correo y un límite de intentos por minuto.
- Todas las cuentas del personal tienen los mismos permisos, y solo se crea la primera, desde la configuración.
- Para cambiar la hora de una cita hay que cancelarla y reservar otra.
- Faltan el mapa, el formulario de contacto y los pagos.

## Licencia

[MIT](LICENSE)
