using System;

namespace Contracts.Messaging
{
    /// <summary>
    /// 为消息类型指定稳定的主题名称。主题建议带版本，例如 plc/production/v1。
    /// 未标记时宿主使用消息类型的完整名称。
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class BusTopicAttribute : Attribute
    {
        public BusTopicAttribute(string topic)
        {
            if (string.IsNullOrWhiteSpace(topic))
            {
                throw new ArgumentException("消息主题不能为空。", nameof(topic));
            }

            Topic = topic;
        }

        public string Topic { get; }
    }
}
