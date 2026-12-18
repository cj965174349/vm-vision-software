using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;

namespace VM.Start.Common.Helper
{
    public static class ObjectExtensions
    {
        private static readonly Dictionary<Type, PropertyInfo[]> PropertyCache = new Dictionary<Type, PropertyInfo[]>();
        private static readonly Dictionary<Type, FieldInfo[]> FieldCache = new Dictionary<Type, FieldInfo[]>();

        public static T Copy<T>(this T source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            var type = source.GetType();
            if (type.IsValueType || type == typeof(string))
                return source;

            var copy =  FormatterServices.GetUninitializedObject(type);;
            var properties = GetCachedProperties(type);
            var fields = GetCachedFields(type);

            foreach (var property in properties)
            {
                if (!property.CanRead || !property.CanWrite) continue;
                var value = property.GetValue(source);
                if (value == null) continue;
                var copyStrategy = GetCopyStrategy(property);
                if (copyStrategy == CopyStrategy.Deep && ShouldDeepCopy(property.PropertyType))
                {
                    property.SetValue(copy,
                        IsCollection(property.PropertyType) ? CopyCollection(value) : Copy(value));
                }
                else
                {
                    property.SetValue(copy, value);
                }
            }

            foreach (var field in fields)
            {
                var value = field.GetValue(source);
                if (value == null) continue;
                var copyStrategy = GetCopyStrategy(field);
                if (copyStrategy == CopyStrategy.Deep && ShouldDeepCopy(field.FieldType))
                {
                    field.SetValue(copy,
                        IsCollection(field.FieldType) ? CopyCollection(value) : Copy(value));
                }
                else
                {
                    field.SetValue(copy, value);
                }
            }

            return (T)copy;
        }

        private static PropertyInfo[] GetCachedProperties(Type type)
        {
            if (!PropertyCache.ContainsKey(type))
            {
                PropertyCache[type] = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
            }
            return PropertyCache[type];
        }

        private static FieldInfo[] GetCachedFields(Type type)
        {
            if (!FieldCache.ContainsKey(type))
            {
                FieldCache[type] = type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
            }
            return FieldCache[type];
        }

        private static bool ShouldDeepCopy(Type type)
        {
            return type.IsClass && type != typeof(string);
        }

        private static CopyStrategy GetCopyStrategy(MemberInfo member)
        {
            var copyAttribute = member.GetCustomAttribute<CopyAttribute>();
            return copyAttribute?.Strategy ?? CopyStrategy.Deep;
        }

        private static bool IsCollection(Type type)
        {
            return typeof(IEnumerable).IsAssignableFrom(type);
        }

        private static object CopyCollection(object source)
        {
            var sourceType = source.GetType();
            var elementType = sourceType.IsArray ? sourceType.GetElementType() : sourceType.GetGenericArguments().FirstOrDefault();
            if (elementType == null)
                return source;

            var collection = Activator.CreateInstance(sourceType);
            foreach (var item in (IEnumerable)source)
            {
                ((IList)collection).Add(Copy(item));
            }

            return collection;
        }
    }
    [AttributeUsage(AttributeTargets.Property)]
    public class CopyAttribute : Attribute
    {
        public CopyStrategy Strategy { get; }

        public CopyAttribute(CopyStrategy strategy)
        {
            Strategy = strategy;
        }
    }

    public enum CopyStrategy
    {
        Deep,
        Shallow
    }
}