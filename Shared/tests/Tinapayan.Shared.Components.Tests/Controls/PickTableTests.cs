using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Syncfusion.Blazor.DropDowns;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>PickField's list as a table under headings, with what's known of an item beside it and a foot that adds one.</summary>
public class PickTableTests
{
    private sealed record Item(string Name, string Category, int OnHand);

    private static readonly Item[] Items = [new("Flour", "Dry", 40), new("Sea Salt", "Dry", 7), new("Cheese", "Cold", 3)];

    private static readonly PickColumn<Item>[] Columns =
        [new("Item", i => i.Name), new("Category", i => i.Category), new("On Hand", i => $"{i.OnHand}") { Width = "80px", IsNumber = true }];

    private static async Task<IRenderedComponent<PickField<Item>>> OpenAsync(BunitContext context, List<string>? added = null, List<Item?>? picked = null)
    {
        var field = context.Render<PickField<Item>>(parameters =>
        {
            parameters
                .Add(f => f.Items, Items)
                .Add(f => f.TextOf, i => i.Name)
                .Add(f => f.Columns, Columns)
                .Add(f => f.Info, item => $"<b>{item.Name}: {item.OnHand}</b>")
                .Add(f => f.ValueChanged, item => picked?.Add(item))
                .Add(f => f.OpenOnShow, true);
            if (added is not null)
            {
                parameters.Add(f => f.OnAddNew, added.Add);
            }
        });
        await field.WaitForAssertionAsync(() => field.FindAll("li.e-list-item").Should().HaveCount(3));
        await field.InvokeAsync(() => field.FindComponent<ComboBoxEvents<int?, PickField<Item>.Choice>>().Instance.Focus.InvokeAsync(new object()));
        return field;
    }

    private static Task TypeAsync(IRenderedComponent<PickField<Item>> field, string text) => field.InvokeAsync(() =>
    {
        var args = new FilteringEventArgs();
        SetText(args, text);
        return field.FindComponent<ComboBoxEvents<int?, PickField<Item>.Choice>>().Instance.Filtering.InvokeAsync(args);
    });

    private static Task EnterAsync(IRenderedComponent<PickField<Item>> field) =>
        field.InvokeAsync(() => field.FindComponent<PickComboBox<Item>>().Instance.EnterOnTyped!());

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Text")]
    private static extern void SetText(FilteringEventArgs args, string text);

    [Test]
    public async Task Its_lines_are_cells_under_headings_in_the_same_columns()
    {
        await using var context = AppServices.NewContext();
        var field = await OpenAsync(context);

        field.FindAll(".pick-headings span").Select(s => s.TextContent).Should().Equal("Item", "Category", "On Hand");
        field.FindAll("li.e-list-item")[1].QuerySelectorAll(".pick-row span").Select(s => s.TextContent).Should().Equal("Sea Salt", "Dry", "7");
        field.FindAll(".pick-row").Select(r => r.GetAttribute("style")).Distinct().Should().ContainSingle();
        field.Find(".pick-lines > div").GetAttribute("style").Should().Be(field.Find(".pick-headings").GetAttribute("style"), "the lines go down between the same columns");
        field.FindAll(".pick-add").Should().BeEmpty("nothing can be added to it");
    }

    [Test]
    public async Task What_it_tells_of_is_the_best_match_typed_or_the_line_under_the_pointer()
    {
        await using var context = AppServices.NewContext();
        List<Item?> picked = [];
        var field = await OpenAsync(context, picked: picked);
        field.Find(".pick-info b").TextContent.Should().Be("Flour: 40", "an empty box's list opens on its first line");

        await TypeAsync(field, "salt");
        field.Find(".pick-info b").TextContent.Should().Be("Sea Salt: 7");

        await field.FindAll("li.e-list-item .pick-row")[0].TriggerEventAsync("onpointerenter", new Microsoft.AspNetCore.Components.Web.PointerEventArgs());
        field.Find(".pick-info b").TextContent.Should().Be("Flour: 40");
        picked.Should().BeEmpty("a look picks nothing");

        await TypeAsync(field, "Yeast");
        field.FindAll(".pick-info b").Should().BeEmpty("nothing matches");
    }

    [Test]
    public async Task Its_info_opens_the_item_told_of_once_the_list_has_closed_with_nothing_picked()
    {
        await using var context = AppServices.NewContext();
        List<Item?> picked = [];
        List<(string Name, bool ListOpen)> opened = [];
        var field = await OpenAsync(context, picked: picked);
        field.FindAll(".pick-info button").Should().BeEmpty("no screen to open it on");
        field.Render(parameters => parameters.Add(f => f.OnOpenItem, item => opened.Add((item.Name, field.FindComponent<PickComboBox<Item>>().Instance.IsOpen))));
        await TypeAsync(field, "salt");

        await field.Find(".pick-info button").ClickAsync(new());

        opened.Should().Equal(("Sea Salt", false));
        picked.Should().BeEmpty();
    }

    [Test]
    public async Task Its_foot_adds_whats_typed_and_leaving_the_box_then_picks_no_near_match()
    {
        await using var context = AppServices.NewContext();
        List<string> added = [];
        List<Item?> picked = [];
        var field = await OpenAsync(context, added, picked);
        await TypeAsync(field, " Salt ");

        field.Find(".pick-add button").TextContent.Trim().Should().Be("Add “Salt” as a new item");
        await field.Find(".pick-add button").ClickAsync(new());
        field.FindComponent<PickComboBox<Item>>().Instance.LeftWithTypedText = true;
        await field.InvokeAsync(() => field.FindComponent<ComboBoxEvents<int?, PickField<Item>.Choice>>().Instance.Blur.InvokeAsync(new object()));

        added.Should().Equal("Salt");
        picked.Should().BeEmpty("Sea Salt was the best match, and it isn't what was asked for");
    }

    [Test]
    public async Task An_item_the_combo_box_hands_back_after_the_foot_was_pressed_is_no_pick()
    {
        await using var context = AppServices.NewContext();
        List<Item?> picked = [];
        var field = await OpenAsync(context, [], picked);
        var box = field.FindComponent<PickComboBox<Item>>();
        await TypeAsync(field, "salt");
        await field.Find(".pick-add button").ClickAsync(new());

        await field.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(1));
        picked.Should().BeEmpty("the arrow keys had moved to it, and the box is only being left");

        await TypeAsync(field, "salt");
        await field.InvokeAsync(() => box.Instance.ValueChanged.InvokeAsync(1));
        picked.Should().Equal([Items[1]], "typed into again, it picks");
    }

    [Test]
    public async Task A_filled_box_tells_of_its_item_until_something_else_is_typed()
    {
        await using var context = AppServices.NewContext();
        var field = await OpenAsync(context);
        field.Render(parameters => parameters.Add(f => f.Value, Items[2]));
        await field.InvokeAsync(() => field.FindComponent<ComboBoxEvents<int?, PickField<Item>.Choice>>().Instance.Focus.InvokeAsync(new object()));

        await TypeAsync(field, "Yeast");

        field.FindAll(".pick-info b").Should().BeEmpty("Cheese isn't what's typed");
    }

    [Test]
    public async Task Enter_adds_only_text_that_matches_nothing()
    {
        await using var context = AppServices.NewContext();
        List<string> added = [];
        var field = await OpenAsync(context, added);

        await EnterAsync(field);
        await TypeAsync(field, "salt");
        await EnterAsync(field);
        added.Should().BeEmpty("nothing typed, then text Sea Salt matches");

        await TypeAsync(field, "Yeast");
        await EnterAsync(field);
        added.Should().Equal("Yeast");
    }
}
