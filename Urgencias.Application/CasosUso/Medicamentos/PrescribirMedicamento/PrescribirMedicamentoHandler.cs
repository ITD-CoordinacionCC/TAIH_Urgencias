using MediatR;
using Urgencias.Application.Comun;
using Urgencias.Application.Comun.Seguridad;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Application.Repositorios;
using Urgencias.Domain.Comun;
using Urgencias.Domain.Entidades;
using Urgencias.Domain.Enums;

namespace Urgencias.Application.CasosUso.Medicamentos.PrescribirMedicamento;

public sealed class PrescribirMedicamentoHandler
    : IRequestHandler<PrescribirMedicamentoCommand, Resultado<PrescribirMedicamentoResponse>>
{
    private readonly IIngresoUrgenciasRepositorio _ingresos;
    private readonly IRegistroClinicoRepositorio _registroClinico;
    private readonly IFarmaciaCliente _farmacia;
    private readonly IExpedienteClinicoCliente _expediente;
    private readonly IUsuarioActual _usuarioActual;

    public PrescribirMedicamentoHandler(
        IIngresoUrgenciasRepositorio ingresos,
        IRegistroClinicoRepositorio registroClinico,
        IFarmaciaCliente farmacia,
        IExpedienteClinicoCliente expediente,
        IUsuarioActual usuarioActual)
    {
        _ingresos = ingresos;
        _registroClinico = registroClinico;
        _farmacia = farmacia;
        _expediente = expediente;
        _usuarioActual = usuarioActual;
    }

    public async Task<Resultado<PrescribirMedicamentoResponse>> Handle(
        PrescribirMedicamentoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();

        // Validación dentro de un comando: se lee del Primario.
        var ingreso = await _ingresos.ObtenerPorFolioAsync(folio, cancellationToken);

        if (ingreso is null)
        {
            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "FOLIO_NO_ENCONTRADO",
                $"No se encontró un ingreso con el folio '{folio}'.");
        }

        if (!ingreso.EstaActivo)
        {
            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "No es posible prescribir en un folio que ya fue egresado.");
        }

        var pacienteUuid = ingreso.PacienteUuid != Guid.Empty
            ? ingreso.PacienteUuid
            : ingreso.PacienteUuidProvisional ?? Guid.Empty;

        // Reintento con el mismo borradorId: no se crea otra receta.
        if (request.BorradorId is { } borradorId &&
            ingreso.Recetas.Find(r => r.Id == borradorId) is { } existente)
        {
            if (existente.EstadoFarmacia != CodigosFarmacia.EstadoPendienteEnvio)
            {
                return Resultado<PrescribirMedicamentoResponse>.Ok(PrescribirMedicamentoResponse.Desde(
                    ingreso.Folio, existente, pendienteEnvio: false, ["Esta receta ya estaba registrada en Farmacia."]));
            }

            return await EnviarAFarmaciaAsync(ingreso, pacienteUuid, existente, [], cancellationToken);
        }

        if (ingreso.Estado != EstadoIngresoUrgencias.EnAtencion)
        {
            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "VALORACION_NO_INICIADA",
                "Primero se debe iniciar la valoración médica del paciente (CU11).");
        }

        if (pacienteUuid == Guid.Empty)
        {
            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "PACIENTE_SIN_UUID",
                "El ingreso no tiene UUID de paciente (ni provisional) para mandar la receta a Farmacia.");
        }

        var partidas = new List<PartidaReceta>();
        foreach (var partida in request.Partidas)
        {
            var clave = partida.ClaveCuadroBasico.Trim();

            MedicamentoCuadroBasico? medicamento;
            try
            {
                medicamento = await _farmacia.BuscarEnCuadroBasicoAsync(clave, cancellationToken);
            }
            catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
            {
                return Resultado<PrescribirMedicamentoResponse>.Fallo(
                    "FARMACIA_NO_DISPONIBLE",
                    "No se pudo consultar el Cuadro Básico en Farmacia. Intenta más tarde.");
            }

            if (medicamento is null)
            {
                return Resultado<PrescribirMedicamentoResponse>.Fallo(
                    "CLAVE_NO_EN_CUADRO_BASICO",
                    $"La clave '{clave}' no está en el Cuadro Básico.");
            }

            partidas.Add(new PartidaReceta
            {
                ClaveCuadroBasico = medicamento.Clave,
                Descripcion = medicamento.Descripcion,
                Dosis = partida.Dosis.Trim(),
                Via = partida.Via,
                Frecuencia = partida.Frecuencia.Trim(),
                Cantidad = partida.Cantidad
            });
        }

        // CU18 por dentro: se compara con la descripción del Cuadro Básico.
        var alergias = await VerificacionAlergias.VerificarAsync(
            _expediente, pacienteUuid, partidas.Select(p => p.Descripcion).ToList(), cancellationToken);

        var hayCoincidencias = alergias.Coincidencias.Count > 0;

        if (hayCoincidencias && !request.ConfirmarPeseAAlergia)
        {
            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "ALERGIA_DETECTADA",
                $"El paciente tiene registrada alergia a: {string.Join(", ", alergias.Coincidencias)}. " +
                "Para prescribir de todos modos confirma y escribe la justificación.");
        }

        var avisos = new List<string>();
        if (!alergias.Verificado)
        {
            avisos.Add(alergias.Aviso ?? "Las alergias no se verificaron.");
        }

        if (hayCoincidencias)
        {
            avisos.Add($"Prescrito pese a alergia registrada a: {string.Join(", ", alergias.Coincidencias)}.");
        }

        var receta = new RecetaUrgencias
        {
            Id = request.BorradorId ?? Guid.NewGuid(),
            Partidas = partidas,
            Indicaciones = string.IsNullOrWhiteSpace(request.Indicaciones) ? null : request.Indicaciones.Trim(),
            EstadoFarmacia = CodigosFarmacia.EstadoPendienteEnvio,
            AlergiasVerificadas = alergias.Verificado,
            AlergiasCoincidentes = alergias.Coincidencias.ToList(),
            JustificacionAlergia = hayCoincidencias ? request.JustificacionAlergia?.Trim() : null,
            PrescritoPor = _usuarioActual.UsuarioId,
            RolRegistro = _usuarioActual.Rol ?? string.Empty,
            PersonalUuid = _usuarioActual.PersonalUuid,
            FechaPrescripcionUtc = DateTimeOffset.UtcNow
        };

        // Se guarda ANTES de enviar: si Farmacia no responde, el Id queda para reintentar sin duplicar.
        if (!await _registroClinico.AgregarRecetaAsync(ingreso.Id, receta, cancellationToken))
        {
            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "INGRESO_NO_ACTIVO",
                "El folio fue egresado mientras se guardaba la receta.");
        }

        return await EnviarAFarmaciaAsync(ingreso, pacienteUuid, receta, avisos, cancellationToken);
    }

    private async Task<Resultado<PrescribirMedicamentoResponse>> EnviarAFarmaciaAsync(
        IngresoUrgencias ingreso,
        Guid pacienteUuid,
        RecetaUrgencias receta,
        List<string> avisos,
        CancellationToken cancellationToken)
    {
        var solicitud = new SolicitudMedicamento(
            receta.Id,
            ingreso.Folio,
            pacienteUuid,
            receta.PersonalUuid,
            receta.Partidas
                .Select(p => new PartidaSolicitudMedicamento(p.ClaveCuadroBasico, p.Dosis, p.Via, p.Frecuencia, p.Cantidad))
                .ToList(),
            receta.Indicaciones);

        try
        {
            var acuse = await _farmacia.EnviarRecetaAsync(solicitud, cancellationToken);

            var surtido = acuse.Partidas
                .Select(p => new PartidaSurtida
                {
                    ClaveCuadroBasico = p.ClaveCuadroBasico,
                    Solicitada = p.Solicitada,
                    Surtida = p.Surtida
                })
                .ToList();
            var ahora = DateTimeOffset.UtcNow;

            await _registroClinico.ActualizarEstadoRecetaAsync(
                ingreso.Id, receta.Id, acuse.FolioFarmacia, acuse.Estado, acuse.Mensaje, surtido, ahora, cancellationToken);

            receta.FolioFarmacia = acuse.FolioFarmacia;
            receta.EstadoFarmacia = acuse.Estado;
            receta.MensajeFarmacia = acuse.Mensaje;
            receta.Surtido = surtido;
            receta.FechaUltimaActualizacionUtc = ahora;

            if (string.Equals(acuse.Estado, CodigosFarmacia.EstadoRechazada, StringComparison.OrdinalIgnoreCase))
            {
                return Resultado<PrescribirMedicamentoResponse>.Fallo(
                    "FARMACIA_RECHAZO_RECETA",
                    $"Farmacia rechazó la receta: {acuse.Mensaje}");
            }

            if (string.Equals(acuse.Estado, CodigosFarmacia.EstadoParcialConVale, StringComparison.OrdinalIgnoreCase))
            {
                avisos.Add("Farmacia no tiene completo algún medicamento: entrega lo disponible y un vale por lo faltante.");
            }

            return Resultado<PrescribirMedicamentoResponse>.Ok(
                PrescribirMedicamentoResponse.Desde(ingreso.Folio, receta, pendienteEnvio: false, avisos));
        }
        catch (HttpRequestException ex) when (FallosModuloExterno.EsRechazoDeDatos(ex))
        {
            await _registroClinico.ActualizarEstadoRecetaAsync(
                ingreso.Id, receta.Id, null, CodigosFarmacia.EstadoRechazada, ex.Message, [], DateTimeOffset.UtcNow, cancellationToken);

            return Resultado<PrescribirMedicamentoResponse>.Fallo(
                "FARMACIA_RECHAZO_RECETA",
                $"Farmacia rechazó la receta: {ex.Message}");
        }
        catch (Exception ex) when (FallosModuloExterno.EsFalloTransitorio(ex, cancellationToken))
        {
            // CONTRATO-HOSPITAL: si no responde en 5 s, la receta queda PENDIENTE y el caso de uso sigue.
            avisos.Add("Farmacia no respondió. La receta quedó guardada; reintenta con borradorId = recetaId y no se duplicará.");

            return Resultado<PrescribirMedicamentoResponse>.Ok(
                PrescribirMedicamentoResponse.Desde(ingreso.Folio, receta, pendienteEnvio: true, avisos));
        }
    }
}
