// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms.UITests;

public class WebBrowserTests : ControlTestBase
{
    private const string Word = "Selectable";

    // The JSON from the issue's repro, already escaped for embedding in the page's script.
    private const string IssueJson = "{\\\"respCode\\\": 1000,\\\"respMsg\\\": \\\"提交成功\\\"}";

    private const string SelectedTextScript =
        "document.selection ? document.selection.createRange().text : String(window.getSelection())";

    private const string Html = """
        <html>
        <body style="margin: 0">
        <span id="word" style="position: absolute; left: 20px; top: 20px; font-size: 32px">Selectable</span>
        </body>
        </html>
        """;

    public WebBrowserTests(ITestOutputHelper testOutputHelper)
        : base(testOutputHelper)
    {
    }

    // Regression test for https://github.com/dotnet/winforms/issues/2910: double-clicking a word in a WebBrowser
    // hosted in a nested ContainerControl (here a SplitContainer) must select it, just like it does elsewhere.
    [WinFormsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task WebBrowser_DoubleClickWord_SelectsWordAsync(bool hostInSplitContainer, bool sitedInContainer)
    {
        using Container components = new();

        await RunFormAsync(
            () =>
            {
                Form form = new() { TopMost = true, ClientSize = new Size(600, 300) };
                WebBrowser browser = new() { Dock = DockStyle.Fill };
                if (sitedInContainer)
                {
                    // Matches the issue's repro, where the browser is added to the form's components container.
                    components.Add(browser);
                }

                if (hostInSplitContainer)
                {
                    SplitContainer splitContainer = new() { Dock = DockStyle.Fill };
                    splitContainer.Panel1.Controls.Add(browser);
                    form.Controls.Add(splitContainer);
                    splitContainer.SplitterDistance = 450;
                }
                else
                {
                    Panel panel = new() { Dock = DockStyle.Fill };
                    panel.Controls.Add(browser);
                    form.Controls.Add(panel);
                }

                return (form, browser);
            },
            async (form, browser) =>
            {
                await LoadDocumentAsync(browser, Html);

                int gotFocusCount = 0;
                browser.GotFocus += (sender, e) => gotFocusCount++;

                Rectangle wordBounds = browser.Document!.GetElementById("word")!.OffsetRectangle;
                Point wordCenter = browser.PointToScreen(new Point(
                    wordBounds.X + wordBounds.Width / 2,
                    wordBounds.Y + wordBounds.Height / 2));

                await MoveMouseAsync(form, wordCenter);
                await InputSimulator.SendAsync(form, inputSimulator => inputSimulator.Mouse.LeftButtonDoubleClick());

                string? selectedText = await GetSelectedTextAsync(browser);
                TestOutputHelper.WriteLine(
                    $"Selected: '{selectedText}', browser GotFocus during double-click: {gotFocusCount}, "
                    + $"form.ActiveControl: {form.ActiveControl?.GetType().Name}");

                Assert.Equal(Word, selectedText?.Trim());
            });
    }

    // Exact replica of the repro attached to https://github.com/dotnet/winforms/issues/2910: the same form
    // layout, WebBrowser subclass, properties and page, double-clicking a property name in the JSON view.
    [WinFormsFact]
    public async Task WebBrowser_Issue2910Replica_DoubleClickSelectsWordAsync()
    {
        using Container components = new();

        await RunFormAsync(
            () =>
            {
                Form form = new()
                {
                    AutoScaleDimensions = new SizeF(6F, 13F),
                    AutoScaleMode = AutoScaleMode.Font,
                    ClientSize = new Size(628, 489),
                    StartPosition = FormStartPosition.CenterScreen,
                    Text = "TestForm"
                };

                SplitContainer splitContainer = new() { Location = new Point(184, 273), TabIndex = 16 };
                IssueWebBrowser browser = new(components)
                {
                    Location = new Point(0, 0),
                    MinimumSize = new Size(20, 22),
                    Name = "webBrowserComponent3",
                    Size = new Size(208, 203)
                };

                splitContainer.Panel1.Controls.Add(browser);
                splitContainer.Size = new Size(416, 203);
                splitContainer.SplitterDistance = 208;
                form.Controls.Add(splitContainer);

                return (form, (WebBrowser)browser);
            },
            async (form, browser) =>
            {
                await LoadDocumentAsync(browser, GetIssueDocumentText(IssueJson));
                HtmlElement target = await FindPropertyNameAsync(browser, "respCode");

                int gotFocusCount = 0;
                browser.GotFocus += (sender, e) => gotFocusCount++;

                Point targetCenter = GetScreenCenter(browser, target);
                await MoveMouseAsync(form, targetCenter);
                await InputSimulator.SendAsync(form, inputSimulator => inputSimulator.Mouse.LeftButtonDoubleClick());

                string? selectedText = await GetSelectedTextAsync(browser);
                TestOutputHelper.WriteLine(
                    $"Replica selected: '{selectedText}', browser GotFocus during double-click: {gotFocusCount}, "
                    + $"form.ActiveControl: {form.ActiveControl?.GetType().Name}, "
                    + $"IE version: {browser.Version}");

                Assert.Contains("respCode", selectedText ?? string.Empty);
            });
    }

    private static async Task<HtmlElement> FindPropertyNameAsync(WebBrowser browser, string name)
    {
        // The page builds its content in its onload handler, so wait for the property name to appear.
        for (int attempt = 0; attempt < 50; attempt++)
        {
            foreach (HtmlElement element in browser.Document!.GetElementsByTagName("span"))
            {
                if (element.GetAttribute("className") == "PropertyName" && element.InnerText?.Contains(name) == true)
                {
                    return element;
                }
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException($"Property name '{name}' not found in the document.");
    }

    private static Point GetScreenCenter(WebBrowser browser, HtmlElement element)
    {
        // Offsets are relative to the offset parent, so add them up to get document coordinates.
        Rectangle bounds = element.OffsetRectangle;
        Point location = bounds.Location;
        for (HtmlElement? parent = element.OffsetParent; parent is not null; parent = parent.OffsetParent)
        {
            location.Offset(parent.OffsetRectangle.Location);
        }

        return browser.PointToScreen(new Point(location.X + bounds.Width / 2, location.Y + bounds.Height / 2));
    }

    private sealed class IssueWebBrowser : WebBrowser
    {
        public IssueWebBrowser(IContainer container)
        {
            container.Add(this);

            SuspendLayout();
            AllowWebBrowserDrop = false;
            Dock = DockStyle.Fill;
            IsWebBrowserContextMenuEnabled = false;
            Margin = new Padding(0);
            MinimumSize = new Size(20, 20);
            Name = "webBrowser1";
            ScriptErrorsSuppressed = true;
            Size = new Size(506, 254);
            TabIndex = 15;
            WebBrowserShortcutsEnabled = false;
            ResumeLayout(false);
        }
    }

    private static async Task LoadDocumentAsync(WebBrowser browser, string html)
    {
        TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        browser.DocumentCompleted += (sender, e) => loaded.TrySetResult();
        browser.DocumentText = html;
        await loaded.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }

    private static async Task<string?> GetSelectedTextAsync(WebBrowser browser)
    {
        // The browser processes the clicks asynchronously, so give it a moment to update the selection.
        string? selectedText = null;
        for (int attempt = 0; attempt < 10 && string.IsNullOrWhiteSpace(selectedText); attempt++)
        {
            await Task.Delay(100);
            selectedText = browser.Document!.InvokeScript("eval", [SelectedTextScript]) as string;
        }

        return selectedText;
    }

    private static string GetIssueDocumentText(string json)
    {
        string html = "<html>\r\n" +
        "	<head>\r\n" +
        "		<meta name=\"viewport\" content=\"width=device-width, minimum-scale=0.1\">\r\n" +
        "		<title>JsonViewer</title>\r\n" +
        "		<style>\r\n" +
        "			body {\r\n" +
        "				font-family: Lucida Console, Georgia;\r\n" +
        "				font-size: 13px;\r\n" +
        "				background-color: #ECECEC;\r\n" +
        "				color: #000000;\r\n" +
        "				border: solid 1px #CECECE;\r\n" +
        "               margin: 0px;\r\n" +
        "			}\r\n" +
        "			.ObjectBrace {\r\n" +
        "				color: #00AA00;\r\n" +
        "				font-weight: bold;\r\n" +
        "			}\r\n" +
        "			.ArrayBrace {\r\n" +
        "				color: #0033FF;\r\n" +
        "				font-weight: bold;\r\n" +
        "			}\r\n" +
        "			.PropertyName {\r\n" +
        "				color: #CC0000;\r\n" +
        "				font-weight: bold;\r\n" +
        "			}\r\n" +
        "			.String {\r\n" +
        "               white-space: pre-wrap;\r\n" +
        "               word-wrap: break-word;\r\n" +
        "               word-break: break-all;\r\n" +
        "				color: #007777;\r\n" +
        "			}\r\n" +
        "			.Number {\r\n" +
        "				color: #AA00AA;\r\n" +
        "			}\r\n" +
        "			.Boolean {\r\n" +
        "				color: #0000FF;\r\n" +
        "			}\r\n" +
        "			.Function {\r\n" +
        "				color: #AA6633;\r\n" +
        "				text-decoration: italic;\r\n" +
        "			}\r\n" +
        "			.Null {\r\n" +
        "				color: #0000FF;\r\n" +
        "			}\r\n" +
        "			.Comma {\r\n" +
        "				color: #000000;\r\n" +
        "				font-weight: bold;\r\n" +
        "			}\r\n" +
        "			code, pre {\r\n" +
        "				padding: 0 3px 2px;\r\n" +
        "				font-family: Menlo,Monaco,Consolas,\"Courier New\",monospace;\r\n" +
        "				font-size: 12px;\r\n" +
        "				color: #333333;\r\n" +
        "				-webkit-border-radius: 3px;\r\n" +
        "				-moz-border-radius: 3px;\r\n" +
        "				border-radius: 3px;\r\n" +
        "			}\r\n" +
        "		</style>\r\n" +
        "	</head>\r\n" +
        "	<body onload=\"Process()\">\r\n" +
        "		<div id=\"Canvas\">Please wait...</div>\r\n" +
        "	</body>\r\n" +
        "	<script>\r\n" +
        "		window.SINGLE_TAB = \"  \";\r\n" +
        "		window.ImgCollapsed = \"data:image/gif;base64,R0lGODlhHAALAMQAAP////7++/z8/Pb29fb18PHx7e/w6/Hw6e3s5unp4+jm2ODg3t3a0dnVy9bQxtLMv8zJurDC1L+9sMK4p32buDMzMwAAAP///wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACH5BAEHABcALAAAAAAcAAsAAAVU4CWOZGmeV0StLBWhsEgBdA1QMUwJvMUTuNyJMihaBodFUFiiECxQKGMpqlSq14uVRCkUEJbEokHVZrdmrqLRsDgekDLzQoFIJni8nKlqrV5zgYIhADs=\";\r\n" +
        "		window.ImgExpanded = \"data:image/gif;base64,R0lGODlhHAALAMQAAP////7++/z8/Pb29fb18PHx7e/w6/Hw6e3s5unp4+Dg3t3a0djY0dnVy9fTxNbQxtLMv8zJurDC1L+9sMK4p32buAAAAP///wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACH5BAEHABcALAAAAAAcAAsAAAVL4CWOZGmel1StbCWhsFgBdA1UMVwJQd8TuNypMigWD4qgsFQhWJ7PhXI5qhQKCERC0ZhSLxUFo+FwQCJeagUyobjd6aWqtXp979QQADs=\";\r\n" +
        "		window.QuoteKeys = true;\r\n" +
        "		function $id(id){ return document.getElementById(id); }\r\n" +
        "		function IsArray(obj) {\r\n" +
        "		  return  obj && \r\n" +
        "				  typeof obj === 'object' && \r\n" +
        "				  typeof obj.length === 'number' &&\r\n" +
        "				  !(obj.propertyIsEnumerable('length'));\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function Process(){\r\n" +
        "		  SetTab();\r\n" +
        "		  window.IsCollapsible = true; //显示控制收起/展开 //$id(\"CollapsibleView\").checked;\r\n" +
        "		  var json = \"" + json + "\"; \r\n" +
        "		  var html = \"\";\r\n" +
        "		  try{\r\n" +
        "			if(json == \"\"){ json = \"\\\"\\\"\";return;}\r\n" +
        "			var obj = eval(\"[\"+json+\"]\");\r\n" +
        "			html = ProcessObject(obj[0], 0, false, false, false);\r\n" +
        "			$id(\"Canvas\").innerHTML = \"<PRE class='CodeContainer'>\"+html+\"</PRE>\";\r\n" +
        "		  }catch(e){\r\n" +
        "			//alert(\"JSON数据格式不正确:\\n\"+e.message);\r\n" +
        "			$id(\"Canvas\").innerHTML = json;\r\n" +
        "		  }\r\n" +
        "		}\r\n" +
        "		\r\n" +
        "		window._dateObj = new Date();\r\n" +
        "		window._regexpObj = new RegExp();\r\n" +
        "		function ProcessObject(obj, indent, addComma, isArray, isPropertyContent){\r\n" +
        "		  var html = \"\";\r\n" +
        "		  var comma = (addComma) ? \"<span class='Comma'>,</span> \" : \"\"; \r\n" +
        "		  var type = typeof obj;\r\n" +
        "		  var clpsHtml =\"\";\r\n" +
        "		  if(IsArray(obj)){\r\n" +
        "			if(obj.length == 0){\r\n" +
        "			  html += GetRow(indent, \"<span class='ArrayBrace'>[ ]</span>\"+comma, isPropertyContent);\r\n" +
        "			}else{\r\n" +
        "			  clpsHtml = window.IsCollapsible ? \"<span><img style='cursor:pointer' src=\\\"\"+window.ImgExpanded+\"\\\" onClick=\\\"ExpImgClicked(this)\\\" /></span><span class='collapsible'>\" : \"\";\r\n" +
        "			  html += GetRow(indent, \"<span class='ArrayBrace'>[</span>\"+clpsHtml, isPropertyContent);\r\n" +
        "			  for(var i = 0; i < obj.length; i++){\r\n" +
        "				html += ProcessObject(obj[i], indent + 1, i < (obj.length - 1), true, false);\r\n" +
        "			  }\r\n" +
        "			  clpsHtml = window.IsCollapsible ? \"</span>\" : \"\";\r\n" +
        "			  html += GetRow(indent, clpsHtml+\"<span class='ArrayBrace'>]</span>\"+comma);\r\n" +
        "			}\r\n" +
        "		  }else if(type == 'object'){\r\n" +
        "			if (obj == null){\r\n" +
        "				html += FormatLiteral(\"null\", \"\", comma, indent, isArray, \"Null\");\r\n" +
        "			}else if (obj.constructor == window._dateObj.constructor) { \r\n" +
        "				html += FormatLiteral(\"new Date(\" + obj.getTime() + \") /*\" + obj.toLocaleString()+\"*/\", \"\", comma, indent, isArray, \"Date\"); \r\n" +
        "			}else if (obj.constructor == window._regexpObj.constructor) {\r\n" +
        "				html += FormatLiteral(\"new RegExp(\" + obj + \")\", \"\", comma, indent, isArray, \"RegExp\"); \r\n" +
        "			}else{\r\n" +
        "			  var numProps = 0;\r\n" +
        "			  for(var prop in obj) numProps++;\r\n" +
        "			  if(numProps == 0){\r\n" +
        "				html += GetRow(indent, \"<span class='ObjectBrace'>{ }</span>\"+comma, isPropertyContent);\r\n" +
        "			  }else{\r\n" +
        "				clpsHtml = window.IsCollapsible ? \"<span><img style='cursor:pointer' src=\\\"\"+window.ImgExpanded+\"\\\" onClick=\\\"ExpImgClicked(this)\\\" /></span><span class='collapsible'>\" : \"\";\r\n" +
        "				html += GetRow(indent, \"<span class='ObjectBrace'>{</span>\"+clpsHtml, isPropertyContent);\r\n" +
        "				var j = 0;\r\n" +
        "				for(var prop in obj){\r\n" +
        "				  var quote = window.QuoteKeys ? \"\\\"\" : \"\";\r\n" +
        "				  html += GetRow(indent + 1, \"<span class='PropertyName'>\"+quote+prop+quote+\"</span>: \"+ProcessObject(obj[prop], indent + 1, ++j < numProps, false, true));\r\n" +
        "				}\r\n" +
        "				clpsHtml = window.IsCollapsible ? \"</span>\" : \"\";\r\n" +
        "				html += GetRow(indent, clpsHtml+\"<span class='ObjectBrace'>}</span>\"+comma);\r\n" +
        "			  }\r\n" +
        "			}\r\n" +
        "		  }else if(type == 'number'){\r\n" +
        "			html += FormatLiteral(obj, \"\", comma, indent, isArray, \"Number\");\r\n" +
        "		  }else if(type == 'boolean'){\r\n" +
        "			html += FormatLiteral(obj, \"\", comma, indent, isArray, \"Boolean\");\r\n" +
        "		  }else if(type == 'function'){\r\n" +
        "			if (obj.constructor == window._regexpObj.constructor) {\r\n" +
        "				html += FormatLiteral(\"new RegExp(\" + obj + \")\", \"\", comma, indent, isArray, \"RegExp\"); \r\n" +
        "			}else{\r\n" +
        "				obj = FormatFunction(indent, obj);\r\n" +
        "				html += FormatLiteral(obj, \"\", comma, indent, isArray, \"Function\");\r\n" +
        "			}\r\n" +
        "		  }else if(type == 'undefined'){\r\n" +
        "			html += FormatLiteral(\"undefined\", \"\", comma, indent, isArray, \"Null\");\r\n" +
        "		  }else{\r\n" +
        "			html += FormatLiteral(obj.toString().split(\"\\\\\").join(\"\\\\\\\\\").split('\"').join('\\\\\"'), \"\\\"\", comma, indent, isArray, \"String\");\r\n" +
        "		  }\r\n" +
        "		  return html;\r\n" +
        "		}\r\n" +
        "		\r\n" +
        "		function FormatLiteral(literal, quote, comma, indent, isArray, style){\r\n" +
        "		  if(typeof literal == 'string')\r\n" +
        "			literal = literal.split(\"<\").join(\"&lt;\").split(\">\").join(\"&gt;\");\r\n" +
        "		  var str = \"<span class='\"+style+\"'>\"+quote+literal+quote+comma+\"</span>\";\r\n" +
        "		  if(isArray) str = GetRow(indent, str);\r\n" +
        "		  return str;\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function FormatFunction(indent, obj){\r\n" +
        "		  var tabs = \"\";\r\n" +
        "		  for(var i = 0; i < indent; i++) tabs += window.TAB;\r\n" +
        "		  var funcStrArray = obj.toString().split(\"\\n\");\r\n" +
        "		  var str = \"\";\r\n" +
        "		  for(var i = 0; i < funcStrArray.length; i++){\r\n" +
        "			str += ((i==0)?\"\":tabs) + funcStrArray[i] + \"\\n\";\r\n" +
        "		  }\r\n" +
        "		  return str;\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function GetRow(indent, data, isPropertyContent){\r\n" +
        "		  var tabs = \"\";\r\n" +
        "		  for(var i = 0; i < indent && !isPropertyContent; i++) tabs += window.TAB;\r\n" +
        "		  if(data != null && data.length > 0 && data.charAt(data.length-1) != \"\\n\")\r\n" +
        "			data = data+\"\\n\";\r\n" +
        "		  return tabs+data;                       \r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function CollapsibleViewClicked(){\r\n" +
        "		  $id(\"CollapsibleViewDetail\").style.visibility = $id(\"CollapsibleView\").checked ? \"visible\" : \"hidden\";\r\n" +
        "		  Process();\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function QuoteKeysClicked(){\r\n" +
        "		  window.QuoteKeys = $id(\"QuoteKeys\").checked;\r\n" +
        "		  Process();\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function CollapseAllClicked(){\r\n" +
        "		  EnsureIsPopulated();\r\n" +
        "		  TraverseChildren($id(\"Canvas\"), function(element){\r\n" +
        "			if(element.className == 'collapsible'){\r\n" +
        "			  MakeContentVisible(element, false);\r\n" +
        "			}\r\n" +
        "		  }, 0);\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function ExpandAllClicked(){\r\n" +
        "		  EnsureIsPopulated();\r\n" +
        "		  TraverseChildren($id(\"Canvas\"), function(element){\r\n" +
        "			if(element.className == 'collapsible'){\r\n" +
        "			  MakeContentVisible(element, true);\r\n" +
        "			}\r\n" +
        "		  }, 0);\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function MakeContentVisible(element, visible){\r\n" +
        "		  var img = element.previousSibling.firstChild;\r\n" +
        "		  if(!!img.tagName && img.tagName.toLowerCase() == \"img\"){\r\n" +
        "			element.style.display = visible ? 'inline' : 'none';\r\n" +
        "			element.previousSibling.firstChild.src = visible ? window.ImgExpanded : window.ImgCollapsed;\r\n" +
        "		  }\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function TraverseChildren(element, func, depth){\r\n" +
        "		  for(var i = 0; i < element.childNodes.length; i++){\r\n" +
        "			TraverseChildren(element.childNodes[i], func, depth + 1);\r\n" +
        "		  }\r\n" +
        "		  func(element, depth);\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function ExpImgClicked(img){\r\n" +
        "		  var container = img.parentNode.nextSibling;\r\n" +
        "		  if(!container) return;\r\n" +
        "		  var disp = \"none\";\r\n" +
        "		  var src = window.ImgCollapsed;\r\n" +
        "		  if(container.style.display == \"none\"){\r\n" +
        "			  disp = \"inline\";\r\n" +
        "			  src = window.ImgExpanded;\r\n" +
        "		  }\r\n" +
        "		  container.style.display = disp;\r\n" +
        "		  img.src = src;\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function CollapseLevel(level){\r\n" +
        "		  EnsureIsPopulated();\r\n" +
        "		  TraverseChildren($id(\"Canvas\"), function(element, depth){\r\n" +
        "			if(element.className == 'collapsible'){\r\n" +
        "			  if(depth >= level){\r\n" +
        "				MakeContentVisible(element, false);\r\n" +
        "			  }else{\r\n" +
        "				MakeContentVisible(element, true);  \r\n" +
        "			  }\r\n" +
        "			}\r\n" +
        "		  }, 0);\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function SetTab(){\r\n" +
        "		  var tabSize = 2; //json缩进单位\r\n" +
        "		  window.TAB = MultiplyString(tabSize, window.SINGLE_TAB);\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function EnsureIsPopulated(){\r\n" +
        "		  if(!$id(\"Canvas\").innerHTML) Process();\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function MultiplyString(num, str){\r\n" +
        "		  var sb =[];\r\n" +
        "		  for(var i = 0; i < num; i++){\r\n" +
        "			sb.push(str);\r\n" +
        "		  }\r\n" +
        "		  return sb.join(\"\");\r\n" +
        "		}\r\n" +
        "\r\n" +
        "		function SelectAllClicked(){\r\n" +
        "		  if(!!document.selection && !!document.selection.empty) {\r\n" +
        "			document.selection.empty();\r\n" +
        "		  } else if(window.getSelection) {\r\n" +
        "			var sel = window.getSelection();\r\n" +
        "			if(sel.removeAllRanges) {\r\n" +
        "			  window.getSelection().removeAllRanges();\r\n" +
        "			}\r\n" +
        "		  }\r\n" +
        "		  var range = \r\n" +
        "			  (!!document.body && !!document.body.createTextRange)\r\n" +
        "\r\n" +
        "				  ? document.body.createTextRange()\r\n" +
        "\r\n" +
        "				  : document.createRange();\r\n" +
        "		  if(!!range.selectNode)\r\n" +
        "			range.selectNode($id(\"Canvas\"));\r\n" +
        "		  else if(range.moveToElementText)\r\n" +
        "			range.moveToElementText($id(\"Canvas\"));\r\n" +
        "		  if(!!range.select)\r\n" +
        "			range.select($id(\"Canvas\"));\r\n" +
        "		  else\r\n" +
        "			window.getSelection().addRange(range);\r\n" +
        "		}\r\n" +
        "	</script>\r\n" +
        "</html>";

        return html;
    }
}
