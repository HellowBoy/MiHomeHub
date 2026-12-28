// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using MiHomeHub.Models;
using Xunit;

namespace MiHomeHub.Tests;

public class CustomerAccountTests
{
    [Fact]
    public void AccountRecord_DefaultsWhenLegacyJsonOmitsCustomerFields()
    {
        const string legacyJson = """{"uid":"10001","nick":"测试用户","avatar":"","savedAt":123,"auth":{}}""";
        var record = JsonSerializer.Deserialize<AccountRecord>(legacyJson);

        Assert.NotNull(record);
        Assert.False(record!.IsCustomer);
        Assert.Equal("", record.Remark);
    }

    [Fact]
    public void AccountRecord_RoundTripsCustomerAndRemark()
    {
        var original = new AccountRecord
        {
            Uid = "20002",
            NickName = "客户昵称",
            IsCustomer = true,
            Remark = "张先生家",
            SavedAt = 456,
        };

        var json = JsonSerializer.Serialize(original);
        var restored = JsonSerializer.Deserialize<AccountRecord>(json);

        Assert.NotNull(restored);
        Assert.True(restored!.IsCustomer);
        Assert.Equal("张先生家", restored.Remark);
        Assert.Equal("客户昵称", restored.NickName);
    }

    [Fact]
    public void AccountOption_DisplayNameKeepsOriginalNameEvenWithRemark()
    {
        var opt = new AccountOption
        {
            Uid = "20002",
            NickName = "原昵称",
            IsCustomer = true,
            Remark = "  李总别墅  ",
        };

        Assert.Equal("原昵称", opt.DisplayName);
        Assert.Equal("原昵称", opt.OriginalName);
        Assert.Contains("李总别墅", opt.ToolTipText);
        Assert.Contains("原昵称", opt.ToolTipText);

        opt.Remark = "";
        Assert.Equal("原昵称", opt.DisplayName);
        Assert.Contains("右键可添加备注", opt.ToolTipText);
        Assert.Contains("长按拖动移至账号", opt.ToolTipText);

        var personal = new AccountOption { Uid = "10001", NickName = "本人", IsCustomer = false };
        Assert.Contains("右键可添加备注", personal.ToolTipText);
        Assert.Contains("长按拖动移至客户", personal.ToolTipText);
    }

    [Fact]
    public void AccountOption_AddPlaceholdersShowCorrectLabels()
    {
        var addPersonal = new AccountOption { Uid = "", IsAdd = true, IsCustomer = false };
        var addCustomer = new AccountOption { Uid = "", IsAdd = true, IsCustomer = true };

        Assert.Equal("登录", addPersonal.DisplayName);
        Assert.Equal("客户", addCustomer.DisplayName);
    }
}
