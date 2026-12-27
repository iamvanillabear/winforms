// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;

namespace ScratchProject;

// Temporary repro for https://github.com/dotnet/winforms/issues/2910. Not for upstream.
//
// Double-click a word in each browser. With the fix, every browser should select the word.
// Without it, the subclass in the SplitContainer doesn't. The issue says the plain WebBrowser in the
// SplitContainer works, but the analysis predicts it fails too: note what actually happens.
[DesignerCategory("Default")]
public partial class Form1 : Form
{
    private const string Html = """
        <html><body style="font-family: Segoe UI; font-size: 14px">
        <p>Double-click any word in this paragraph to select it.</p>
        <p>The quick brown fox jumps over the lazy dog.</p>
        </body></html>
        """;

    public Form1()
    {
        InitializeComponent();
        Text = "Issue #2910 repro";
        ClientSize = new Size(900, 500);

        // Same shape as the issue's repro: a WebBrowser subclass sited in the form's components container.
        IssueWebBrowser issueBrowser = new(components!) { DocumentText = Html };
        WebBrowser plainBrowser = new() { Dock = DockStyle.Fill, DocumentText = Html };
        WebBrowser panelBrowser = new() { Dock = DockStyle.Fill, DocumentText = Html };

        SplitContainer splitContainer = new() { Dock = DockStyle.Fill };
        splitContainer.Panel1.Controls.Add(Labeled("SplitContainer: WebBrowser subclass (issue repro)", issueBrowser));
        splitContainer.Panel2.Controls.Add(Labeled("SplitContainer: plain WebBrowser", plainBrowser));

        Panel panel = new() { Dock = DockStyle.Bottom, Height = 160 };
        panel.Controls.Add(Labeled("Panel: plain WebBrowser (control case, always worked)", panelBrowser));

        Controls.Add(splitContainer);
        Controls.Add(panel);
    }

    private static Control Labeled(string text, Control content)
    {
        Panel host = new() { Dock = DockStyle.Fill };
        host.Controls.Add(content);
        host.Controls.Add(new Label { Text = text, Dock = DockStyle.Top, Height = 24 });
        return host;
    }

    private sealed class IssueWebBrowser : WebBrowser
    {
        public IssueWebBrowser(IContainer container)
        {
            container.Add(this);
            Dock = DockStyle.Fill;
            AllowWebBrowserDrop = false;
            IsWebBrowserContextMenuEnabled = false;
            ScriptErrorsSuppressed = true;
            WebBrowserShortcutsEnabled = false;
        }
    }
}
