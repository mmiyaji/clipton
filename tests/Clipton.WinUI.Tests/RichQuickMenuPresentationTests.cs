using Clipton.WinUI;

namespace Clipton.WinUI.Tests;

public sealed class RichQuickMenuPresentationTests
{
    [Fact]
    public void ImmediateInvoke_RejectsLatePreviewAndFocusRetry_AndAcceptsOneAction()
    {
        var menu = new RichQuickMenuPresentation();
        var shownVersion = menu.Version;
        var updates = 0;
        var invocations = 0;
        var delayed = new Queue<Action>();

        void UpdateWindow()
        {
            if (menu.CanUpdate(shownVersion))
            {
                updates++;
            }
        }

        // Queued before Enter, but completed after the menu begins the paste handoff.
        delayed.Enqueue(UpdateWindow); // image decode completion
        delayed.Enqueue(UpdateWindow); // focus retry
        Assert.True(menu.TryDismiss(out var dismissalVersion));
        delayed.Enqueue(() =>
        {
            if (menu.IsCurrentDismissal(dismissalVersion))
            {
                invocations++;
            }
        });

        Assert.False(menu.TryDismiss(out _)); // duplicate/queued Enter
        while (delayed.TryDequeue(out var callback))
        {
            callback();
        }

        Assert.Equal(0, updates);
        Assert.Equal(1, invocations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reopen_DoesNotApplyOldUpdatesOrAcceptOldDismissal(bool dismissNewMenu)
    {
        var menu = new RichQuickMenuPresentation();
        var firstVersion = menu.Version;
        Assert.True(menu.TryDismiss(out var oldDismissal));

        menu.Reset(isActive: true);
        var secondVersion = menu.Version;
        Assert.False(menu.CanUpdate(firstVersion));
        Assert.True(menu.CanUpdate(secondVersion));
        if (dismissNewMenu)
        {
            Assert.True(menu.TryDismiss(out var newDismissal));
            Assert.True(menu.IsCurrentDismissal(newDismissal));
        }

        Assert.False(menu.IsCurrentDismissal(oldDismissal));
    }

    [Fact]
    public void Close_InvalidatesPendingActionEvenIfMenuWasAlreadyHidden()
    {
        var menu = new RichQuickMenuPresentation();
        Assert.True(menu.TryDismiss(out var pendingAction));

        menu.Reset(isActive: false);

        Assert.False(menu.IsCurrentDismissal(pendingAction));
        Assert.False(menu.CanUpdate(menu.Version));
    }
}
