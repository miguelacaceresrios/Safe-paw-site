-- btree_gist permite mezclar igualdad (veterinario) y solapamiento (horario) en una misma restricción.
create extension if not exists btree_gist;

create table services (
    id               int generated always as identity primary key,
    name             text not null unique,
    description      text not null,
    duration_minutes int  not null check (duration_minutes between 10 and 480),
    active           boolean not null default true
);

create table vets (
    id        int generated always as identity primary key,
    name      text not null unique,
    specialty text not null,
    active    boolean not null default true
);

create table shifts (
    id           int generated always as identity primary key,
    vet_id       int not null references vets,
    weekday      int not null check (weekday between 0 and 6), -- 0 = domingo, igual que DayOfWeek en .NET
    start_minute int not null check (start_minute >= 0),
    end_minute   int not null check (end_minute <= 1440),
    check (start_minute < end_minute),
    constraint shifts_do_not_overlap
        exclude using gist (vet_id with =, weekday with =, int4range(start_minute, end_minute) with &&)
);

create table time_off (
    id     int generated always as identity primary key,
    vet_id int not null references vets,
    during tstzrange not null check (not isempty(during)),
    reason text not null
);

create index time_off_by_vet on time_off using gist (vet_id, during);

create table owners (
    id    int generated always as identity primary key,
    name  text not null,
    email text not null unique check (email = lower(email))
);

create table pets (
    id       int generated always as identity primary key,
    owner_id int not null references owners,
    name     text not null,
    species  text not null
);

create unique index pets_by_owner_and_name on pets (owner_id, lower(name));

create table appointments (
    id            int generated always as identity primary key,
    vet_id        int not null references vets,
    service_id    int not null references services,
    pet_id        int not null references pets,
    during        tstzrange not null check (not isempty(during)),
    status        text not null default 'scheduled'
                  check (status in ('scheduled', 'attended', 'no_show', 'cancelled')),
    contact_phone text not null,
    reason        text not null,
    notes         text not null default '',
    token_hash    bytea not null unique,
    created_at    timestamptz not null,

    -- La última palabra la tiene la base: ni un error en el código ni dos servidores a la vez
    -- pueden dejar dos citas cruzadas para un veterinario o para una mascota.
    constraint vet_is_free exclude using gist (vet_id with =, during with &&) where (status <> 'cancelled'),
    constraint pet_is_free exclude using gist (pet_id with =, during with &&) where (status <> 'cancelled')
);

create index appointments_by_start on appointments (lower(during));

-- Los correos se guardan en la misma transacción que la cita y se envían después.
create table outbox (
    id             bigint generated always as identity primary key,
    appointment_id int not null references appointments,
    kind           text not null check (kind in ('confirmation', 'reminder', 'cancellation')),
    recipient      text not null,
    subject        text not null,
    body           text not null,
    send_after     timestamptz not null,
    attempts       int not null default 0,
    last_error     text,
    sent_at        timestamptz
);

create index outbox_pending on outbox (send_after) where sent_at is null;

create table staff (
    id            int generated always as identity primary key,
    email         text not null unique check (email = lower(email)),
    password_hash text not null
);
