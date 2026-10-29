using System;
using System.Reflection;
using System.Windows.Forms;
using FastReport;
using FastReport.Design;
using FastReport.Design.StandardDesigner;

namespace RevisorFRX.Preview;

/// <summary>
/// Abre o .frx no Designer do FastReport, opcionalmente com um componente já selecionado
/// (vindo de um achado do RevisorFRX). O relatório é carregado SEM o modo layout — é o
/// arquivo real, e salvar no designer grava nele.
/// </summary>
internal static class Designer
{
    public static void Abrir(string frxPath, string? selecionar)
    {
        var report = new Report();
        report.Load(frxPath);
        report.Compressed = false; // .frx legível (diff no Git), como no FrxHarness

        using var form = new DesignerForm();
        form.Designer.Report = report;

        if (!string.IsNullOrEmpty(selecionar))
            form.Shown += (_, _) => Selecionar(form.Designer, report, selecionar!);

        Application.Run(form);
        report.Dispose();
    }

    private static void Selecionar(DesignerControl designer, Report report, string nome)
    {
        if (report.FindObject(nome) is not Base obj) return;

        try
        {
            // A aba do relatório (ActiveReportTab) e o tipo dela (ReportTab) são internal no
            // FastReport 2022 — por reflexão. Sem isso, a seleção funciona, mas a página
            // exibida pode não ser a do componente.
            var page = obj is PageBase p ? p : obj.Page;
            var aba = typeof(FastReport.Design.Designer)
                .GetProperty("ActiveReportTab", BindingFlags.Instance | BindingFlags.NonPublic)?
                .GetValue(designer);
            if (aba != null && page != null)
                aba.GetType().GetProperty("ActivePage")?.SetValue(aba, page);

            designer.SelectedObjects.Clear();
            designer.SelectedObjects.Add(obj);
            designer.SelectionChanged(null);
        }
        catch
        {
            // Seleção é conveniência: se a API interna mudar, o designer abre normalmente.
        }
    }
}
