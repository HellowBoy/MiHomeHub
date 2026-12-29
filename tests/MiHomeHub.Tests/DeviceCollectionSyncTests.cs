// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MiHomeHub.Models;
using MiHomeHub.ViewModels;
using Xunit;

namespace MiHomeHub.Tests;

public class DeviceCollectionSyncTests
{
    private static MijiaDevice Dev(string did) => new() { Did = did, Name = did };

    [Fact]
    public void Reorder_UsesMoveInsteadOfReset()
    {
        var a = Dev("1");
        var b = Dev("2");
        var c = Dev("3");
        var target = new ObservableCollection<MijiaDevice> { a, b, c };
        var actions = new List<NotifyCollectionChangedAction>();
        target.CollectionChanged += (_, e) => actions.Add(e.Action);

        MainViewModel.SyncDeviceCollection(target, new[] { c, a, b });

        Assert.Equal(new[] { c, a, b }, target);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
        Assert.All(actions, act => Assert.Equal(NotifyCollectionChangedAction.Move, act));
    }

    [Fact]
    public void MixedRemoveInsertMove_ProducesExactDesiredOrder()
    {
        var a = Dev("1");
        var b = Dev("2");
        var c = Dev("3");
        var d = Dev("4");
        var target = new ObservableCollection<MijiaDevice> { a, b, c };
        var actions = new List<NotifyCollectionChangedAction>();
        target.CollectionChanged += (_, e) => actions.Add(e.Action);

        MainViewModel.SyncDeviceCollection(target, new[] { d, c, a });

        Assert.Equal(new[] { d, c, a }, target);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, actions);
    }

    [Fact]
    public void IdenticalSequence_EmitsNoNotifications()
    {
        var a = Dev("1");
        var b = Dev("2");
        var target = new ObservableCollection<MijiaDevice> { a, b };
        var fired = false;
        target.CollectionChanged += (_, _) => fired = true;

        MainViewModel.SyncDeviceCollection(target, new[] { a, b });

        Assert.False(fired);
    }
}
