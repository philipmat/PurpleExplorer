using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using PurpleExplorer.Helpers;
using PurpleExplorer.Models;
using static PurpleExplorer.Helpers.MessageSyntaxHighlighter;

namespace PurpleExplorer.Controls;

public sealed class MessageContentTextBlock : SelectableTextBlock
{
    private const int MaxHighlightedTokens = 12_000;

    public static readonly StyledProperty<string?> SourceTextProperty =
        AvaloniaProperty.Register<MessageContentTextBlock, string?>(nameof(SourceText));

    public static readonly StyledProperty<MessageContentFormat?> SyntaxProperty =
        AvaloniaProperty.Register<MessageContentTextBlock, MessageContentFormat?>(nameof(Syntax));

    private static readonly SyntaxPalette LightPalette = new(0x0451A5, 0xA31515, 0x643298, 0x386B24, 0x693D37);
    private static readonly SyntaxPalette DarkPalette = new(0x9CDCFE, 0xF4AF98, 0xD2AFF0, 0xA0C888, 0xC3CED9);

    public MessageContentTextBlock()
    {
        ActualThemeVariantChanged += (_, _) => UpdateContent();
    }

    public string? SourceText
    {
        get => GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    public MessageContentFormat? Syntax
    {
        get => GetValue(SyntaxProperty);
        set => SetValue(SyntaxProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SourceTextProperty || change.Property == SyntaxProperty) UpdateContent();
    }

    private void UpdateContent()
    {
        string text = SourceText ?? string.Empty;
        List<SyntaxToken>? tokens = Syntax is { } syntax && text.Length > 0
            ? Tokenize(text, syntax).Take(MaxHighlightedTokens + 1).ToList()
            : null;

        // Avalonia creates a styled element per run. Keep dense payloads responsive and selectable.
        if (tokens is null || tokens.Count == 0 || tokens.Count > MaxHighlightedTokens)
        {
            Inlines = null;
            Text = text;
            return;
        }

        SyntaxPalette palette = ActualThemeVariant == ThemeVariant.Dark ? DarkPalette : LightPalette;
        var inlines = new InlineCollection();
        var position = 0;
        foreach (SyntaxToken token in tokens)
        {
            if (position < token.Start)
                inlines.Add(new Run(text[position..token.Start]));

            position = token.Start + token.Length;
            inlines.Add(new Run(text[token.Start..position]) { Foreground = palette.GetBrush(token.Kind) });
        }

        if (position < text.Length)
            inlines.Add(new Run(text[position..]));

        Text = null;
        Inlines = inlines;
    }

    private sealed class SyntaxPalette(uint name, uint text, uint literal, uint comment, uint markup)
    {
        private readonly IBrush _name = CreateBrush(name);
        private readonly IBrush _text = CreateBrush(text);
        private readonly IBrush _literal = CreateBrush(literal);
        private readonly IBrush _comment = CreateBrush(comment);
        private readonly IBrush _markup = CreateBrush(markup);

        public IBrush? GetBrush(TokenKind kind) => kind switch
        {
            TokenKind.Name => _name,
            TokenKind.String => _text,
            TokenKind.Literal => _literal,
            TokenKind.Comment => _comment,
            TokenKind.Markup => _markup,
            _ => null
        };

        private static IBrush CreateBrush(uint rgb) => new ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000 | rgb));
    }
}
