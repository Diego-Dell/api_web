# Comprobación de concurrencia en Supabase

No inicia una API en localhost. Usa la base compartida dentro de una transacción y siempre la revierte, incluidos los registros de auditoría creados por la prueba.

Definir `VETLINK_TEST_CONFIG` con la ruta a una configuración privada que contenga `ConnectionStrings:Supabase`, fuera del repositorio, y ejecutar:

```text
dotnet run --project tests/Comprobaciones/Comprobaciones.csproj
```

La segunda edición desactualizada debe producir `DbUpdateConcurrencyException`. No subir la configuración privada ni su cadena de conexión.

Antes del despliegue, aplicar `Sql/202612010001_identidad_registros.sql`. Conserva los UUID generados en el móvil al crear tratamientos y prevenciones mediante las funciones existentes.
