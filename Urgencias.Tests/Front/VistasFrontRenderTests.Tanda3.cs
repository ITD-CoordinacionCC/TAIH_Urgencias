using System.Net;
using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Egreso.EgresarPaciente;
using Urgencias.Application.CasosUso.Estabilizacion.RegistrarManiobraEstabilizacion;
using Urgencias.Application.CasosUso.Insumos.ConfirmarAlertaInsumo;
using Urgencias.Application.CasosUso.Insumos.ConsultarAlertasInsumos;
using Urgencias.Application.CasosUso.Medicamentos.RegistrarAdministracionMedicamento;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarProcedimiento;
using Urgencias.Application.CasosUso.Traslado.ConsultarDisponibilidadPiso;
using Urgencias.Application.CasosUso.Traslado.ConsultarProcedimientosQuirofano;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudCirugia;
using Urgencias.Application.CasosUso.Traslado.EnviarSolicitudPiso;
using Urgencias.Application.CasosUso.Triage.ConsultarTableroEspera;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Xunit;

namespace Urgencias.Tests.Front;

/// <summary>
/// Tercera tanda (Persona C): tablero, egreso, administración de medicamentos, estabilización,
/// solicitudes a Piso y Quirófano. Las pruebas de una misma clase corren en serie, así que los
/// interruptores de "módulo caído" no se pisan entre sí.
/// </summary>
public sealed partial class VistasFrontRenderTests
{
    /// <summary>0 = responde, 1 = responde con error, 2 = lanza excepción (módulo caído), 3 = responde sin existencias.</summary>
    private static int _almacen;
    private static int _pisoDisponibilidad;
    private static int _quirofanoCatalogo;

    private static async Task ConModulo(Action<int> poner, int estado, Func<Task> prueba)
    {
        poner(estado);
        try
        {
            await prueba();
        }
        finally
        {
            poner(0);
        }
    }

    private static Resultado<T> SegunEstado<T>(int estado, Func<Resultado<T>> ok) => estado switch
    {
        1 => Resultado<T>.Fallo("MODULO_NO_DISPONIBLE", "El módulo no respondió."),
        2 => throw new HttpRequestException("Módulo caído"),
        _ => ok()
    };

    private static void AgregarRespuestasTanda3(ISender sender)
    {
        // Tablero
        Responder<ConsultarTableroEsperaQuery, IReadOnlyList<PacienteTableroDto>>(sender, q =>
            Resultado<IReadOnlyList<PacienteTableroDto>>.Ok(q.Estado == EstadoIngresoUrgencias.EnAtencion ? [] : Tablero()));
        Responder<ConsultarAlertasInsumosQuery, IReadOnlyList<AlertaInsumoDto>>(sender, _ =>
            SegunEstado<IReadOnlyList<AlertaInsumoDto>>(_almacen, () => Resultado<IReadOnlyList<AlertaInsumoDto>>.Ok(
            [
                new AlertaInsumoDto("ALR-1", "Gasas estériles", "AGOTADO", new DateTime(2026, 12, 12, 9, 15, 0, DateTimeKind.Unspecified)),
                new AlertaInsumoDto("ALR-2", "Jeringas 5 ml", null, null)
            ])));
        Responder<ConfirmarAlertaInsumoCommand, ConfirmarAlertaInsumoResponse>(sender, c => c.AlertaId == "ALR-FALLA"
            ? Resultado<ConfirmarAlertaInsumoResponse>.Fallo("ALERTA_NO_ENCONTRADA", "Almacén no encontró la alerta.")
            : Resultado<ConfirmarAlertaInsumoResponse>.Ok(new ConfirmarAlertaInsumoResponse(c.AlertaId, Guid.NewGuid(), DateTimeOffset.UtcNow)));

        // Egreso
        Responder<EgresarPacienteCommand, EgresarPacienteResponse>(sender, c => c.Folio switch
        {
            "URG-EGR-ENVIADO" => Resultado<EgresarPacienteResponse>.Ok(new EgresarPacienteResponse(c.Folio, c.Tipo, DateTimeOffset.UtcNow, "ENVIADO", "EXP-2026-55", null)),
            "URG-EGR-PENDIENTE" => Resultado<EgresarPacienteResponse>.Ok(new EgresarPacienteResponse(c.Folio, c.Tipo, DateTimeOffset.UtcNow, "PENDIENTE_ENVIO", null, "Expediente no respondió; se reintentará.")),
            _ => Resultado<EgresarPacienteResponse>.Fallo("DIAGNOSTICO_REQUERIDO", "Registra un diagnóstico antes de egresar.")
        });

        // Administración de medicamentos y estabilización
        Responder<RegistrarAdministracionMedicamentoCommand, RegistrarAdministracionMedicamentoResponse>(sender, c => c.Folio == "URG-FALLA"
            ? Resultado<RegistrarAdministracionMedicamentoResponse>.Fallo("INGRESO_NO_ACTIVO", "El ingreso ya no está activo.")
            : Resultado<RegistrarAdministracionMedicamentoResponse>.Ok(new RegistrarAdministracionMedicamentoResponse(
                Guid.NewGuid(), c.Folio, c.Medicamento, c.Dosis, c.Unidad, c.Via, c.HoraAdministracion, DateTimeOffset.UtcNow)));
        Responder<RegistrarManiobraEstabilizacionCommand, RegistrarManiobraEstabilizacionResponse>(sender, c => c.Folio == "URG-FALLA"
            ? Resultado<RegistrarManiobraEstabilizacionResponse>.Fallo("INGRESO_NO_ACTIVO", "El ingreso ya no está activo.")
            : Resultado<RegistrarManiobraEstabilizacionResponse>.Ok(new RegistrarManiobraEstabilizacionResponse(
                Guid.NewGuid(), c.Folio, c.Tipo, c.CodigoActivado, c.Resultado, c.Inicio, c.Fin, DateTimeOffset.UtcNow)));
        Responder<RegistrarProcedimientoCommand, RegistrarProcedimientoResponse>(sender, c => c.Folio == "URG-FALLA"
            ? Resultado<RegistrarProcedimientoResponse>.Fallo("INGRESO_NO_ACTIVO", "El ingreso ya no está activo.")
            : Resultado<RegistrarProcedimientoResponse>.Ok(new RegistrarProcedimientoResponse(Guid.NewGuid(), c.Folio, c.Tipo, c.Descripcion, DateTimeOffset.UtcNow)));

        // Piso
        Responder<ConsultarDisponibilidadPisoQuery, DisponibilidadPisoDto>(sender, _ =>
            SegunEstado(_pisoDisponibilidad, () => Resultado<DisponibilidadPisoDto>.Ok(new DisponibilidadPisoDto(_pisoDisponibilidad == 3 ? 0 : 4, []))));
        Responder<EnviarSolicitudPisoCommand, EnviarSolicitudPisoResponse>(sender, c => Resultado<EnviarSolicitudPisoResponse>.Ok(
            c.Folio.EndsWith("PENDIENTE", StringComparison.Ordinal)
                ? new EnviarSolicitudPisoResponse(c.Folio, Guid.NewGuid(), null, "PENDIENTE_ENVIO", true)
                : new EnviarSolicitudPisoResponse(c.Folio, Guid.NewGuid(), "PH-RC-2026-000099", "SOLICITADA", false)));

        // Quirófano
        Responder<ConsultarProcedimientosQuirofanoQuery, IReadOnlyList<ProcedimientoQuirurgicoDto>>(sender, _ =>
            SegunEstado<IReadOnlyList<ProcedimientoQuirurgicoDto>>(_quirofanoCatalogo, () => Resultado<IReadOnlyList<ProcedimientoQuirurgicoDto>>.Ok(
                [new ProcedimientoQuirurgicoDto("PRC-001", "Apendicectomía", "Cirugía general", 60)])));
        Responder<EnviarSolicitudCirugiaCommand, EnviarSolicitudCirugiaResponse>(sender, c => Resultado<EnviarSolicitudCirugiaResponse>.Ok(
            c.Folio.EndsWith("PENDIENTE", StringComparison.Ordinal)
                ? new EnviarSolicitudCirugiaResponse(c.Folio, Guid.NewGuid(), null, "PENDIENTE_ENVIO", true, [])
                : new EnviarSolicitudCirugiaResponse(c.Folio, Guid.NewGuid(), "QX-SOL-2026-000045", "SOLICITADA", false,
                    ["Quirófano pedirá la sangre a Banco de Sangre."])));
    }

    private static IReadOnlyList<PacienteTableroDto> Tablero() =>
    [
        new("URG-T-1", Guid.NewGuid(), "Paciente Rojo", true, PrioridadTriage.Rojo, Guid.NewGuid(), true, "Paro", null, null,
            EstadoIngresoUrgencias.EnEsperaDeAtencion, "En espera de atención", DateTimeOffset.UtcNow.AddMinutes(-75), 75),
        new("URG-T-2", Guid.NewGuid(), "Paciente Naranja", false, PrioridadTriage.Naranja, Guid.NewGuid(), false, "Dolor", "Consultorio 1", "Dr. Uno",
            EstadoIngresoUrgencias.EnAtencion, "En atención", DateTimeOffset.UtcNow.AddMinutes(-20), 20),
        new("URG-T-3", Guid.NewGuid(), "Paciente Amarillo", false, PrioridadTriage.Amarillo, Guid.NewGuid(), false, "Fiebre", null, null,
            EstadoIngresoUrgencias.EnEsperaDeAtencion, "En espera de atención", DateTimeOffset.UtcNow, 0),
        new("URG-T-4", Guid.NewGuid(), "Paciente Verde", false, PrioridadTriage.Verde, Guid.NewGuid(), false, "Tos", null, null,
            EstadoIngresoUrgencias.EnEsperaDeAtencion, "En espera de atención", DateTimeOffset.UtcNow, 1),
        new("URG-T-5", Guid.NewGuid(), "Paciente Azul", false, PrioridadTriage.Azul, Guid.NewGuid(), false, "Receta", null, null,
            EstadoIngresoUrgencias.EnEsperaDeAtencion, "En espera de atención", DateTimeOffset.UtcNow, 2),
        new("URG-T-6", Guid.NewGuid(), "Paciente Sin Triage", false, null, null, false, "Mareo", null, null,
            EstadoIngresoUrgencias.EnEsperaDeTriage, "En espera de triage", DateTimeOffset.UtcNow, 3)
    ];

    // ------------------------------------------------------------------
    // Tablero (Index)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Tablero_Medico_VePrioridadesAlertasYAccionesMedicas()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/");

        foreach (var texto in new[] { "Alerta roja", "No identificado", "Sin clasificar", "Sin asignar", "1 h 15 min", "20 min",
                     "text-bg-orange", "text-bg-primary", "Reclasificar", "Pedir cirugía", "Enviar a piso", "Gasas estériles", "AGOTADO", "12/12 09:15" })
        {
            Assert.Contains(texto, html);
        }

        Assert.DoesNotContain("Administrar medicamento", html);
        Assert.DoesNotContain(">Confirmar<", html);
    }

    [Fact]
    public async Task Tablero_Enfermeria_PuedeConfirmarAlertasYAdministrar()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Enfermeria), "/?estado=999");

        Assert.Contains(">Confirmar<", html);
        Assert.Contains("Administrar medicamento", html);
        Assert.DoesNotContain("Pedir cirugía", html);
    }

    [Fact]
    public async Task Tablero_Recepcion_NoVeAccionesClinicas()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Recepcionista), "/");

        Assert.Contains("Paciente Rojo", html);
        Assert.DoesNotContain("Estabilización", html);
        Assert.DoesNotContain("Gasas estériles", html);
    }

    [Fact]
    public async Task Tablero_FiltroSinPacientes_LoAvisa()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/?estado=EnAtencion");

        Assert.Contains("No hay pacientes en espera con ese filtro.", html);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Tablero_AlmacenNoResponde_SigueFuncionando(int estado)
    {
        await ConModulo(v => _almacen = v, estado, async () =>
        {
            var html = await Html(await ClienteConSesion(RolesUrgencias.Enfermeria), "/");

            Assert.Contains("No se pudieron consultar las alertas de insumos", html);
            Assert.Contains("Paciente Rojo", html);
        });
    }

    [Theory]
    [InlineData("ALR-1", "Confirmaste la alerta ALR-1")]
    [InlineData("ALR-FALLA", "Almacén no encontró la alerta.")]
    public async Task Tablero_EnfermeriaConfirmaAlerta_MuestraResultado(string alertaId, string texto)
    {
        var client = await ClienteConSesion(RolesUrgencias.Enfermeria);

        var html = await Enviar(client, "/", "/?handler=ConfirmarAlerta", new Dictionary<string, string> { ["alertaId"] = alertaId });

        Assert.Contains(texto, html);
    }

    [Fact]
    public async Task Tablero_MedicoNoPuedeConfirmarAlertas()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);
        var campos = new Dictionary<string, string>
        {
            ["alertaId"] = "ALR-1",
            // El tablero del médico no tiene formularios POST; el token antiforgery sirve en cualquier página de su sesión.
            ["__RequestVerificationToken"] = await TokenDe(client, "/Egreso/Egresar")
        };

        var respuesta = await client.PostAsync("/?handler=ConfirmarAlerta", new FormUrlEncodedContent(campos));

        Assert.NotEqual(HttpStatusCode.OK, respuesta.StatusCode);
    }

    // ------------------------------------------------------------------
    // Egreso (CU26)
    // ------------------------------------------------------------------

    [Fact]
    public async Task Egresar_Get_PrellenaElFolio()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Egresar?folio=URG-EGR-ENVIADO");

        Assert.Contains("value=\"URG-EGR-ENVIADO\"", html);
    }

    [Fact]
    public async Task Egresar_Enviado_MuestraFolioDeExpediente()
    {
        var html = await Enviar(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Egresar", "/Egreso/Egresar",
            new Dictionary<string, string> { ["Folio"] = "URG-EGR-ENVIADO", ["Datos.Tipo"] = "AltaDomicilio", ["Datos.IndicacionesEgreso"] = "Reposo" });

        Assert.Contains("Reporte recibido por Expediente", html);
        Assert.Contains("EXP-2026-55", html);
        Assert.Contains("alert-success", html);
    }

    [Fact]
    public async Task Egresar_Defuncion_Pendiente_MuestraAvisoYMandaHoraYCausa()
    {
        var html = await Enviar(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Egresar", "/Egreso/Egresar",
            new Dictionary<string, string>
            {
                ["Folio"] = "URG-EGR-PENDIENTE",
                ["Datos.Tipo"] = "Defuncion",
                ["Datos.FechaHoraDefuncion"] = "2026-12-12T10:30",
                ["Datos.CausaDefuncionCie10"] = " i46.9 ",
                ["Datos.Observaciones"] = "Sin respuesta"
            });

        Assert.Contains("PENDIENTE_ENVIO", html);
        Assert.Contains("Expediente no respondió", html);
        Assert.Contains("alert-warning", html);
    }

    [Fact]
    public async Task Egresar_Rechazado_MuestraElError()
    {
        var html = await Enviar(await ClienteConSesion(RolesUrgencias.Medico), "/Egreso/Egresar", "/Egreso/Egresar",
            new Dictionary<string, string> { ["Folio"] = "URG-EGR-SINDX", ["Datos.Tipo"] = "TrasladoPiso", ["Datos.FolioDestino"] = "PH-RC-1" });

        Assert.Contains("Registra un diagnóstico antes de egresar.", html);
    }

    // ------------------------------------------------------------------
    // Administración de medicamentos (enfermería) y estabilización
    // ------------------------------------------------------------------

    [Fact]
    public async Task Administracion_Registra_YMuestraDosisYVia()
    {
        var client = await ClienteConSesion(RolesUrgencias.Enfermeria);

        var html = await Enviar(client, "/Atencion/Administracion?folio=URG-ADM", "/Atencion/Administracion",
            new Dictionary<string, string>
            {
                ["Folio"] = "URG-ADM",
                ["Medicamento"] = " Paracetamol ",
                ["Dosis"] = "500",
                ["Unidad"] = "Mg",
                ["Via"] = "Oral",
                ["HoraAdministracion"] = "2026-12-12T08:00",
                ["ClaveCuadroBasico"] = "010.000.0104.00",
                ["Observaciones"] = "Sin reacción"
            });

        Assert.Contains("Registrado: <strong>Paracetamol</strong> 500 Mg, vía Oral", html);
    }

    [Fact]
    public async Task Administracion_SinHoraYConError_MuestraElError()
    {
        var client = await ClienteConSesion(RolesUrgencias.Enfermeria);

        var html = await Enviar(client, "/Atencion/Administracion", "/Atencion/Administracion",
            new Dictionary<string, string> { ["Folio"] = "URG-FALLA", ["Medicamento"] = "Ketorolaco", ["Dosis"] = "30" });

        Assert.Contains("El ingreso ya no está activo.", html);
    }

    [Theory]
    [InlineData("CodigoInfarto", true)]
    [InlineData("Ninguno", false)]
    public async Task Estabilizacion_Maniobra_MuestraCodigoSoloSiSeActivo(string codigo, bool conFin)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);
        var campos = new Dictionary<string, string>
        {
            ["Folio"] = "URG-EST",
            ["Maniobra.Tipo"] = "ReanimacionCardiopulmonar",
            ["Maniobra.Inicio"] = "2026-12-12T07:00",
            ["Maniobra.Resultado"] = "RespuestaParcial",
            ["Maniobra.CodigoActivado"] = codigo,
            ["Maniobra.Observaciones"] = conFin ? "RCP 2 ciclos" : " "
        };
        if (conFin)
        {
            campos["Maniobra.Fin"] = "2026-12-12T07:20";
        }

        var html = await Enviar(client, "/Atencion/Estabilizacion?folio=URG-EST", "/Atencion/Estabilizacion?handler=Maniobra", campos);

        Assert.Contains("Maniobra registrada", html);
        Assert.Equal(codigo == "CodigoInfarto", html.Contains(">CodigoInfarto</span>", StringComparison.Ordinal));
        Assert.Contains("Ver historial", html);
    }

    [Theory]
    [InlineData("Sonda nasogástrica", "Sonda nasogástrica")]
    [InlineData("", "Sutura")]
    public async Task Estabilizacion_Procedimiento_MuestraDescripcionOTipo(string descripcion, string esperado)
    {
        var client = await ClienteConSesion(RolesUrgencias.Enfermeria);

        var html = await Enviar(client, "/Atencion/Estabilizacion", "/Atencion/Estabilizacion?handler=Procedimiento",
            new Dictionary<string, string>
            {
                ["Folio"] = "URG-EST",
                ["Procedimiento.Tipo"] = "Sutura",
                ["Procedimiento.Descripcion"] = descripcion,
                ["Procedimiento.RegionAnatomica"] = "Antebrazo"
            });

        Assert.Contains($"Procedimiento registrado: <strong>{esperado}</strong>", html);
    }

    [Theory]
    [InlineData("Maniobra")]
    [InlineData("Procedimiento")]
    public async Task Estabilizacion_Rechazada_MuestraElError(string handler)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Atencion/Estabilizacion", $"/Atencion/Estabilizacion?handler={handler}",
            new Dictionary<string, string> { ["Folio"] = "URG-FALLA" });

        Assert.Contains("El ingreso ya no está activo.", html);
    }

    // ------------------------------------------------------------------
    // Enviar a Piso (CU25) y pedir cirugía (CU24)
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("URG-PISO-OK", "PH-RC-2026-000099")]
    [InlineData("URG-PISO-PENDIENTE", "Piso no respondió.")]
    public async Task Piso_Solicitar_MuestraFolioOPendiente(string folio, string texto)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, $"/Piso/Solicitar?folio={folio}", "/Piso/Solicitar",
            new Dictionary<string, string> { ["Datos.Folio"] = folio, ["Datos.ServicioDestino"] = "TerapiaIntensiva", ["Datos.EsUrgente"] = "true", ["Datos.Motivo"] = "Neumonía" });

        Assert.Contains(texto, html);
        Assert.Contains("4 cama(s) libre(s)", html);
    }

    [Fact]
    public async Task Piso_Solicitar_SinDatos_MuestraValidacionYNoEnvia()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Piso/Solicitar", "/Piso/Solicitar", new Dictionary<string, string>());

        Assert.Contains("El folio de ingreso es obligatorio.", html);
        Assert.Contains("Indica el motivo del ingreso a piso.", html);
    }

    [Theory]
    [InlineData(1, "No se pudo consultar la disponibilidad de Piso")]
    [InlineData(2, "No se pudo consultar la disponibilidad de Piso")]
    [InlineData(3, "0 cama(s) libre(s)")]
    public async Task Piso_Solicitar_DisponibilidadSinCamasOCaida(int estado, string texto)
    {
        await ConModulo(v => _pisoDisponibilidad = v, estado, async () =>
        {
            var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Piso/Solicitar");

            Assert.Contains(texto, html);
        });
    }

    [Theory]
    [InlineData("URG-QX-OK", "QX-SOL-2026-000045")]
    [InlineData("URG-QX-PENDIENTE", "Quirófano no respondió.")]
    public async Task Quirofano_Solicitar_ConSangre_MuestraFolioOPendiente(string folio, string texto)
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, $"/Quirofano/Solicitar?folio={folio}", "/Quirofano/Solicitar",
            new Dictionary<string, string>
            {
                ["Datos.Folio"] = folio,
                ["Datos.ClaveProcedimiento"] = "PRC-001",
                ["Datos.Diagnostico"] = "Apendicitis aguda",
                ["Datos.Cie10"] = "K35.8",
                ["Datos.TipoCirugia"] = "Emergencia",
                ["Datos.RequiereSangre"] = "true",
                ["Datos.ComponenteSangre"] = "ERITROCITOS",
                ["Datos.UnidadesSangre"] = "2"
            });

        Assert.Contains(texto, html);
        Assert.Contains("Apendicectomía", html);
    }

    [Fact]
    public async Task Quirofano_Solicitar_SinDatos_MuestraValidacion()
    {
        var client = await ClienteConSesion(RolesUrgencias.Medico);

        var html = await Enviar(client, "/Quirofano/Solicitar", "/Quirofano/Solicitar", new Dictionary<string, string>());

        Assert.Contains("Elige el procedimiento.", html);
        Assert.Contains("El código CIE-10 es obligatorio.", html);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Quirofano_Solicitar_CatalogoCaido_PermiteEscribirLaClave(int estado)
    {
        await ConModulo(v => _quirofanoCatalogo = v, estado, async () =>
        {
            var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Quirofano/Solicitar?folio=URG-QX-OK");

            Assert.DoesNotContain("Apendicectomía", html);
            Assert.Contains("No se pudo cargar el catálogo de Quirófano", html);
        });
    }

    [Fact]
    public async Task Quirofano_Estado_SinFolio_SoloMuestraElFormulario()
    {
        var html = await Html(await ClienteConSesion(RolesUrgencias.Medico), "/Quirofano/Estado");

        Assert.Contains("Estado de una solicitud de cirugía", html);
        Assert.DoesNotContain("Aún no programada", html);
    }
}
