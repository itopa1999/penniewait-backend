#!/bin/sh
set -eu

if [ -z "${ConnectionStrings__Postgres:-}" ]; then
    echo "ERROR: ConnectionStrings__Postgres is not configured."
    exit 1
fi

echo "Applying pending PENNIEWAIT database migrations..."

/app/migrate --connection "$ConnectionStrings__Postgres"

echo "Database migrations completed successfully."
echo "Starting PENNIEWAIT API..."

exec dotnet PennieWait.Api.dll
