using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace HundoBuddy;

/// <summary>
/// Reflection that is asked many times in each picture, compiled once into a plain call.
///
/// Each question by reflection leaves a few small things behind: a list for the answers, a box around each number. With
/// some forty parts of HundoBuddy asking who else is here, that was most of what it left for the game to clean up.
/// </summary>
internal static class Compiled
{
    /// <summary>Reads a property of an object whose type is only known when Nitrox is there.</summary>
    public static Func<object, T> Getter<T>(PropertyInfo property)
    {
        ParameterExpression of = Expression.Parameter(typeof(object));
        Expression value = Expression.Property(Expression.Convert(of, property.DeclaringType), property);
        return Expression.Lambda<Func<object, T>>(Expression.Convert(value, typeof(T)), of).Compile();
    }

    public static Action<object, T> Setter<T>(PropertyInfo property)
    {
        ParameterExpression of = Expression.Parameter(typeof(object)), value = Expression.Parameter(typeof(T));
        return Expression.Lambda<Action<object, T>>(
            Expression.Assign(Expression.Property(Expression.Convert(of, property.DeclaringType), property), value), of, value).Compile();
    }

    /// <summary>For a method such as bool TryFind(ushort id, out Player player). Null when it finds nothing.</summary>
    public static Func<object, T, object> Finder<T>(MethodInfo find)
    {
        ParameterExpression of = Expression.Parameter(typeof(object)), id = Expression.Parameter(typeof(T));
        ParameterExpression found = Expression.Variable(find.GetParameters()[1].ParameterType.GetElementType());
        return Expression.Lambda<Func<object, T, object>>(Expression.Block(new[] { found },
            Expression.Condition(Expression.Call(Expression.Convert(of, find.DeclaringType), find, id, found),
                Expression.Convert(found, typeof(object)), Expression.Constant(null))), of, id).Compile();
    }

    /// <summary>For a method that gives all of something. The numbers of them go into a list.</summary>
    public static Action<object, List<T>> Lister<T>(MethodInfo all, PropertyInfo number)
    {
        ParameterExpression of = Expression.Parameter(typeof(object)), into = Expression.Parameter(typeof(List<T>));
        MethodInfo fill = typeof(Compiled).GetMethod(nameof(Fill), BindingFlags.NonPublic | BindingFlags.Static)
            .MakeGenericMethod(typeof(T), number.DeclaringType);
        return Expression.Lambda<Action<object, List<T>>>(
            Expression.Call(fill, Expression.Call(Expression.Convert(of, all.DeclaringType), all), into, Expression.Constant(Getter<T>(number))), of, into).Compile();
    }

    private static void Fill<T, TOf>(IEnumerable<TOf> all, List<T> into, Func<object, T> number) where TOf : class
    {
        if (all is Dictionary<T, TOf>.ValueCollection values)
        {
            foreach (TOf one in values) // As what it is, going through it leaves nothing behind.
            {
                Add(one, into, number);
            }
            return;
        }
        foreach (TOf one in all)
        {
            Add(one, into, number);
        }
    }

    private static void Add<T>(object one, List<T> into, Func<object, T> number)
    {
        if (one != null)
        {
            into.Add(number(one));
        }
    }
}
