using MediatR;
using NSubstitute;
using Urgencias.Application.CasosUso.Atencion.RegistrarNotaEvolucion;
using Urgencias.Application.CasosUso.Imagenologia.SolicitarEstudioImagen;
using Urgencias.Application.CasosUso.Procedimientos.RegistrarConsentimientoInformado;
using Urgencias.Application.CasosUso.Sangre.SolicitarSangreEstabilizacion;
using Urgencias.Application.CasosUso.Valoracion.BuscarDiagnosticosCie10;
using Urgencias.Application.CasosUso.Valoracion.IniciarValoracionMedica;
using Urgencias.Application.CasosUso.Valoracion.RegistrarDiagnostico;
using Urgencias.Application.CasosUso.Valoracion.RegistrarNotaInicial;
using Urgencias.Application.Comun;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Constantes;
using Urgencias.Domain.Enums;
using Urgencias.Web.Pages.Valoracion;
using Xunit;
using static Urgencias.Tests.Front.PaginaPruebas;

namespace Urgencias.Tests.Front;

/// <summary>
/// Ramas que faltaban en los PageModels de Valoración: cuando MediatR lanza un fallo de infraestructura,
/// EjecutarAsync devuelve null y la pantalla deja el error sin perder lo capturado.
/// </summary>
public sealed class PaginasValoracionRamasTests
{
    private const string MensajeCaido = "no está disponible";

    private static ISender SenderCaido<T>() =>
        Substitute.For<ISender>().Lanza<T>(new HttpRequestException("Módulo caído"));

    // ---- Atender ----

    [Fact]
    public async Task Atender_ModuloCaido_NoMuestraValoracionNiAvisoNiResultados()
    {
        var iniciar = Preparar(new AtenderModel(SenderCaido<IniciarValoracionMedicaResponse>()) { Folio = Folio }, RolesUrgencias.Medico);
        await iniciar.OnPostIniciarAsync(CancellationToken.None);

        Assert.Null(iniciar.Valoracion);
        Assert.Null(iniciar.Aviso);
        Assert.Contains(MensajeCaido, Errores(iniciar));

        var buscar = Preparar(new AtenderModel(SenderCaido<IReadOnlyList<DiagnosticoCie10Dto>>()) { Buscar = " infarto " }, RolesUrgencias.Medico);
        await buscar.OnGetAsync(CancellationToken.None);

        Assert.Empty(buscar.Resultados);
        Assert.Contains(MensajeCaido, Errores(buscar));
    }

    [Theory]
    [InlineData(null, null, "", "")]
    [InlineData(" URG-20261212-00000001 ", " i21.9 ", "URG-20261212-00000001", "I21.9")]
    public async Task Atender_Diagnostico_ModuloCaido_ConservaLoCapturado(
        string? folio, string? codigo, string folioEnviado, string codigoEnviado)
    {
        var sender = SenderCaido<RegistrarDiagnosticoResponse>();
        var pagina = Preparar(new AtenderModel(sender) { Folio = folio, Codigo = codigo, Observaciones = "  " }, RolesUrgencias.Medico);

        await pagina.OnPostDiagnosticoAsync(CancellationToken.None);

        Assert.Null(pagina.DiagnosticoRegistrado);
        Assert.Equal(codigo, pagina.Codigo);
        Assert.Equal(TipoDiagnostico.Principal, pagina.Tipo);
        Assert.Contains(MensajeCaido, Errores(pagina));
        await SeEnvioUnaVez<RegistrarDiagnosticoCommand, RegistrarDiagnosticoResponse>(sender,
            c => c.Folio == folioEnviado && c.CodigoCie10 == codigoEnviado && c.Observaciones == null);
    }

    // ---- Consentimiento ----

    [Fact]
    public async Task Consentimiento_ModuloCaido_NoRegistraYConservaLosDatos()
    {
        var pagina = Preparar(new ConsentimientoModel(SenderCaido<RegistrarConsentimientoInformadoResponse>())
        {
            Folio = Folio,
            Datos = new ConsentimientoModel.DatosConsentimiento { ClaveProcedimiento = "PRC-001", NombreOtorgante = "Ana López" }
        }, RolesUrgencias.Medico);

        await pagina.OnPostAsync(CancellationToken.None);

        Assert.Null(pagina.Registrado);
        Assert.Equal("PRC-001", pagina.Datos.ClaveProcedimiento);
        Assert.Contains(MensajeCaido, Errores(pagina));
    }

    // ---- Notas ----

    [Fact]
    public async Task Notas_ModuloCaido_NoRegistraYConservaLoEscrito()
    {
        var inicial = Preparar(new NotasModel(SenderCaido<RegistrarNotaInicialResponse>())
        {
            Folio = Folio,
            Inicial = new NotasModel.DatosNotaInicial { ResumenInterrogatorio = "Dolor torácico" }
        }, RolesUrgencias.Medico);
        await inicial.OnPostInicialAsync(CancellationToken.None);

        Assert.Null(inicial.NotaInicialRegistrada);
        Assert.Equal("Dolor torácico", inicial.Inicial.ResumenInterrogatorio);
        Assert.Contains(MensajeCaido, Errores(inicial));

        var evolucion = Preparar(new NotasModel(SenderCaido<RegistrarNotaEvolucionResponse>())
        {
            Folio = Folio,
            Evolucion = new NotasModel.DatosEvolucion { Evolucion = "Mejoría del dolor" }
        }, RolesUrgencias.Medico);
        await evolucion.OnPostEvolucionAsync(CancellationToken.None);

        Assert.Null(evolucion.EvolucionRegistrada);
        Assert.Equal("Mejoría del dolor", evolucion.Evolucion.Evolucion);
        Assert.Contains(MensajeCaido, Errores(evolucion));
    }

    // ---- Sangre ----

    [Theory]
    [InlineData("Solicitar")]
    [InlineData("Adicionales")]
    [InlineData("Estado")]
    public async Task Sangre_ModuloCaido_NoGuardaSolicitudNiCambiaElFolioDeBanco(string accion)
    {
        var pagina = Preparar(new SangreModel(SenderCaido<SolicitudSangreResponse>())
        {
            Folio = Folio,
            FolioBancoSangre = "BS-2026-01"
        }, RolesUrgencias.Medico);

        var envio = accion switch
        {
            "Solicitar" => pagina.OnPostSolicitarAsync(CancellationToken.None),
            "Adicionales" => pagina.OnPostAdicionalesAsync(CancellationToken.None),
            _ => pagina.OnPostEstadoAsync(CancellationToken.None)
        };
        await envio;

        Assert.Null(pagina.Solicitud);
        Assert.Equal("BS-2026-01", pagina.FolioBancoSangre);
        Assert.Contains(MensajeCaido, Errores(pagina));
    }

    // ---- Imagenología ----

    [Fact]
    public async Task Imagenologia_ModuloCaido_NoMuestraSolicitudNiEstado()
    {
        var solicitar = Preparar(new ImagenologiaModel(SenderCaido<SolicitarEstudioImagenResponse>())
        {
            Folio = Folio,
            FolioEstudio = "IMG-PREVIO",
            Indicaciones = "Dolor abdominal"
        }, RolesUrgencias.Medico);
        await solicitar.OnPostSolicitarAsync(CancellationToken.None);

        Assert.Null(solicitar.Solicitud);
        Assert.Equal("IMG-PREVIO", solicitar.FolioEstudio);
        Assert.Equal("Dolor abdominal", solicitar.Indicaciones);
        Assert.Contains(MensajeCaido, Errores(solicitar));

        var consultar = Preparar(new ImagenologiaModel(SenderCaido<EstadoEstudioImagenDto>()) { FolioEstudio = " IMG-2026-000001 " }, RolesUrgencias.Medico);
        await consultar.OnGetAsync(CancellationToken.None);

        Assert.Null(consultar.EstadoEstudio);
        Assert.Contains(MensajeCaido, Errores(consultar));
    }

    [Fact]
    public async Task Imagenologia_Solicitar_ExitoSinCuerpo_ConservaElFolioDeEstudio()
    {
        var sender = Substitute.For<ISender>().Responde(Resultado<SolicitarEstudioImagenResponse>.Ok(null!));
        var pagina = Preparar(new ImagenologiaModel(sender)
        {
            Folio = Folio,
            FolioEstudio = "IMG-PREVIO",
            Indicaciones = "Control"
        }, RolesUrgencias.Medico);

        await pagina.OnPostSolicitarAsync(CancellationToken.None);

        Assert.Null(pagina.Solicitud);
        Assert.Equal("IMG-PREVIO", pagina.FolioEstudio);
        Assert.Null(pagina.Indicaciones);
    }
}
