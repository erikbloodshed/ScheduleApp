using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// Ctrl+S (registerSaveKey, SaveButton): presses the Save on show, once the field with the cursor has been left so what's half
/// typed is saved too, and puts the cursor back after. Never the Save of a screen under a dialog, and never the browser's own.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class SaveKeyTests(EdgeBrowser edge)
{
    private const string OneSave =
        """
        <span id="vim-mode" hidden></span>
        <input id="name" type="text">
        <button class="save-key save-one">Save</button>
        """;

    private const string SaveByRow =
        """
        <div class="card"><table><tbody>
            <tr><td><input id="first" type="text"></td><td><button class="save-key saves-row save-first">Save</button></td></tr>
            <tr><td><input id="second" type="text"></td><td><button class="save-key saves-row save-second">Save</button></td></tr>
            <tr><td><input id="new" type="text"></td><td></td></tr>
          </tbody></table></div>
        <div class="card"><input id="cut-off" type="text"><button class="save-key saves-card save-cut-off">Save</button></div>
        """;

    [Test]
    public async Task Ctrl_S_saves_what_was_half_typed_and_puts_the_cursor_back()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EvaluateAsync(
            """
            () => {
                window.order = [];
                document.getElementById("name").addEventListener("change", () => window.order.push("change"));
                window.dotNetAnswers["save-one"] = () => { window.order.push("save:" + document.activeElement.id); return new Promise(done => setTimeout(done, 50)); };
            }
            """);
        await page.Page.ClickAsync("#name");
        await page.Keyboard.TypeAsync("Ube");

        await page.Keyboard.PressAsync("Control+s");

        await page.Page.WaitForFunctionAsync("() => window.order.length === 2 && document.activeElement?.id === 'name'");
        (await page.EvaluateAsync<string[]>("window.order")).Should().Equal("change", "save:");
        (await page.ValueOfAsync("#name")).Should().Be("Ube");
    }

    [Test]
    public async Task With_the_cursor_nowhere_it_saves_too()
    {
        await using var page = await OpenAsync(OneSave, "save-one");

        await page.Keyboard.PressAsync("Control+s");

        await page.Page.WaitForFunctionAsync("() => window.dotNetCalls.length > 0");
        (await page.CallsAsync()).Should().Equal("save-one");
    }

    [Test]
    [Arguments("s")]
    [Arguments("Control+Shift+s")]
    [Arguments("Control+Alt+s")]
    public async Task Other_keys_dont_save(string key)
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.Page.ClickAsync("#name");

        await page.Keyboard.PressAsync(key);
        await page.Page.WaitForTimeoutAsync(200);

        (await page.CallsAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task Held_down_it_saves_once()
    {
        await using var page = await OpenAsync(OneSave, "save-one");

        await page.Keyboard.DownAsync("Control");
        await page.Keyboard.DownAsync("s");
        await page.Keyboard.DownAsync("s");
        await page.Keyboard.DownAsync("s");
        await page.Page.WaitForTimeoutAsync(200);

        (await page.CallsAsync()).Should().Equal("save-one");
    }

    // The browser's own Ctrl+S saves the page as a file, which nobody means here.
    [Test]
    public async Task With_no_Save_on_show_it_does_nothing_and_the_browsers_own_doesnt_come_up()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EvaluateAsync(
            """
            () => {
                document.querySelector(".save-one").style.display = "none";
                window.addEventListener("keydown", e => window.prevented = e.defaultPrevented);
            }
            """);
        await page.Page.ClickAsync("#name");

        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(200);

        (await page.CallsAsync()).Should().BeEmpty();
        (await page.FocusedIdAsync()).Should().Be("name", "the cursor isn't taken for nothing");
        (await page.EvaluateAsync<bool>("window.prevented")).Should().BeTrue();
    }

    [Test]
    public async Task Under_a_dialog_the_screens_Save_isnt_pressed_and_the_dialogs_is()
    {
        await using var page = await OpenAsync(OneSave, "save-one", "save-settings");
        await page.EvaluateAsync(
            """() => document.body.insertAdjacentHTML("beforeend", '<div class="e-dialog e-popup e-popup-open"><input id="rate" type="text"></div>')""");
        await page.Page.ClickAsync("#rate");
        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(200);
        (await page.CallsAsync()).Should().BeEmpty("the record under Settings can't be seen");

        await page.EvaluateAsync(
            """() => document.querySelector(".e-dialog").insertAdjacentHTML("beforeend", '<button class="save-key save-settings">Save</button>')""");
        await page.Keyboard.PressAsync("Control+s");

        await page.Page.WaitForFunctionAsync("() => window.dotNetCalls.length > 0");
        (await page.CallsAsync()).Should().Equal("save-settings");
    }

    [Test]
    public async Task What_leaving_the_field_asks_is_answered_before_anything_is_saved()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EvaluateAsync(
            """
            () => document.getElementById("name").addEventListener("blur", () =>
                document.body.insertAdjacentHTML("beforeend", '<div class="e-dialog e-popup e-popup-open">Add the category?</div>'))
            """);
        await page.Page.ClickAsync("#name");

        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(300);

        (await page.CallsAsync()).Should().BeEmpty();
        (await page.FocusedIdAsync()).Should().BeEmpty("the cursor isn't put back under the question");
    }

    [Test]
    public async Task A_cursor_put_elsewhere_meanwhile_stays_there()
    {
        await using var page = await OpenAsync(OneSave + """<input id="other" type="text">""", "save-one");
        await page.EvaluateAsync("() => { window.dotNetAnswers['save-one'] = () => document.getElementById('other').focus(); }");
        await page.Page.ClickAsync("#name");

        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(300);

        (await page.FocusedIdAsync()).Should().Be("other");
    }

    // A new record saved: its boxes are drawn afresh, as the form is another record's from then on.
    [Test]
    public async Task A_field_drawn_afresh_by_the_save_gets_the_cursor_back()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EvaluateAsync("() => { window.dotNetAnswers['save-one'] = () => { document.getElementById('name').outerHTML = '<input id=\"name\" type=\"text\" class=\"fresh\">'; }; }");
        await page.Page.ClickAsync("#name");

        await page.Keyboard.PressAsync("Control+s");

        await page.Page.WaitForFunctionAsync("() => document.activeElement?.classList.contains('fresh')");
    }

    // RMS's brand prices: the table draws the saved lines in a turn of its own, after the save says it's done.
    [Test]
    public async Task A_table_drawn_afresh_just_after_the_save_gets_the_cursor_back_in_the_same_cell()
    {
        await using var page = await OpenAsync(
            """
            <table class="line-grid"><tbody>
              <tr><td></td><td><input type="text"></td><td><input type="text"></td></tr>
              <tr><td></td><td><input type="text"></td><td><input type="text" id="cell"></td></tr>
            </tbody></table>
            <button class="save-key save-one">Save</button>
            """, "save-one");
        await page.EvaluateAsync(
            """
            () => {
                window.dotNetAnswers["save-one"] = () => { setTimeout(() => {
                    const rows = document.querySelector("tbody");
                    rows.innerHTML = rows.innerHTML.replace('id="cell"', 'class="fresh"');
                }, 30); };
            }
            """);
        await page.Page.ClickAsync("#cell");

        await page.Keyboard.PressAsync("Control+s");

        await page.Page.WaitForFunctionAsync("() => document.activeElement?.classList.contains('fresh')");
    }

    [Test]
    [Arguments("first", "save-first")]
    [Arguments("second", "save-second")]
    [Arguments("cut-off", "save-cut-off")]
    [Arguments("new", null)]
    public async Task With_a_Save_for_each_row_its_the_one_in_the_cursors_row(string field, string? saved)
    {
        await using var page = await OpenAsync(SaveByRow, "save-first", "save-second", "save-cut-off");
        await page.Page.ClickAsync($"#{field}");

        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(300);

        (await page.CallsAsync()).Should().Equal(saved is null ? [] : [saved]);
    }

    // BMS's Security: Ctrl+S in the password boxes said "Auto-lock saved", with the password not changed.
    [Test]
    public async Task A_cards_only_Save_isnt_pressed_from_another_card()
    {
        await using var page = await OpenAsync(
            """
            <div class="card"><input id="password" type="text"></div>
            <div class="card"><button class="save-key saves-card save-lock">Save</button></div>
            """, "save-lock");
        await page.Page.ClickAsync("#password");

        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(300);

        (await page.CallsAsync()).Should().BeEmpty();
        (await page.FocusedIdAsync()).Should().Be("password");
    }

    [Test]
    public async Task Pressed_twice_quickly_it_saves_once_after_whats_typed_has_landed()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EvaluateAsync(
            """
            () => {
                window.order = [];
                document.getElementById("name").addEventListener("change", () => setTimeout(() => window.order.push("landed"), 60));
                window.dotNetAnswers["save-one"] = () => { window.order.push("save"); return new Promise(done => window.saved = done); };
            }
            """);
        await page.Page.ClickAsync("#name");
        await page.Keyboard.TypeAsync("Ube");

        // Under way until told, however late the second press comes: once it's done, another press saves again, rightly.
        await page.Keyboard.PressAsync("Control+s");
        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(300);
        await page.Page.WaitForFunctionAsync("() => window.saved");
        (await page.EvaluateAsync<string[]>("window.order")).Should().Equal("landed", "save");

        await page.EvaluateAsync("() => window.saved()");
        await page.Page.WaitForFunctionAsync("() => document.activeElement?.id === 'name'");
        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForFunctionAsync("() => window.order.length === 3");
    }

    [Test]
    public async Task Typed_while_it_saves_letters_arent_the_Vim_keys_commands()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EnableVimKeysAsync();
        await page.EvaluateAsync(
            """
            () => {
                window.heard = [];
                document.addEventListener("keydown", e => window.heard.push(e.key), true);
                window.dotNetAnswers["save-one"] = () => new Promise(done => window.saved = done);
            }
            """);
        await page.Page.ClickAsync("#name");
        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForFunctionAsync("() => window.saved");

        await page.Keyboard.TypeAsync("fd?");
        (await page.EvaluateAsync<string[]>("window.heard")).Should().NotContain(["f", "d", "?"]);

        await page.EvaluateAsync("window.saved()");
        await page.Page.WaitForFunctionAsync("() => document.activeElement?.id === 'name'");
        await page.Keyboard.TypeAsync("Ube");
        (await page.ValueOfAsync("#name")).Should().Be("Ube", "it's typed into again, as it was");
    }

    [Test]
    public async Task A_Save_let_go_of_isnt_pressed()
    {
        await using var page = await OpenAsync(OneSave, "save-one");
        await page.EvaluateAsync("window.saves[0].dispose()");

        await page.Keyboard.PressAsync("Control+s");
        await page.Page.WaitForTimeoutAsync(200);

        (await page.CallsAsync()).Should().BeEmpty();
    }

    /// <summary>The page with each Save registered as its button does it, its calls recorded under the button's own class.</summary>
    private async Task<ScriptPage> OpenAsync(string markup, params string[] saves)
    {
        var page = await ScriptPage.OpenAsync(edge, markup);
        await page.EvaluateAsync(
            """
            keys => {
                window.saves = keys.map(key => tinapayan.registerSaveKey(
                    { invokeMethodAsync: name => window.dotNet.invokeMethodAsync(name === "SaveFromKeyAsync" ? key : name) }, key));
            }
            """, saves);
        return page;
    }
}
