// ********************************************
//  ClassName：       ViewModelBase.cs
//  CreateTime：      2026-11-30  17:02
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:02
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace StockLab.UI.Common;

/// <summary>
/// 视图模型基类：提供属性变更通知与 SetProperty 辅助方法，
/// 子类属性统一采用「私有字段 + SetProperty」写法。
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// 赋值并在值变化时触发通知。
    /// </summary>
    /// <typeparam name="T">属性类型。</typeparam>
    /// <param name="field">属性背后的字段引用。</param>
    /// <param name="value">新值。</param>
    /// <param name="propertyName">属性名，默认由编译器填入。</param>
    /// <returns>是否真正发生了变化。</returns>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>触发属性变更通知。</summary>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>批量触发属性变更通知。</summary>
    protected void OnPropertyChanged(params string[] propertyNames)
    {
        foreach (var name in propertyNames)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
