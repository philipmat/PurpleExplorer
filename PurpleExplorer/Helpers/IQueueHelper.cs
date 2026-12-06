using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PurpleExplorer.Models;
using Message = PurpleExplorer.Models.Message;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;

namespace PurpleExplorer.Helpers;

public interface IQueueHelper
{
    Task<IList<ServiceBusQueue>> GetQueues(ServiceBusConnectionString connectionString);
    Task<ServiceBusQueue> GetQueue(ServiceBusConnectionString connectionString, string queuePath);
    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content);
    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message);
    Task<IList<Message>> GetMessages(ServiceBusConnectionString connectionString, string queueName);
    Task<IList<Message>> GetDlqMessages(ServiceBusConnectionString connectionString, string queueName);
    Task DeadletterMessage(ServiceBusConnectionString connectionString, string queue, Message message);

    Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string queue,
        Message message,
        bool isDlq);

    Task ResubmitDlqMessage(ServiceBusConnectionString connectionString, string queue, Message message);
    Task<long> PurgeMessages(ServiceBusConnectionString connectionString, string queue, bool isDlq);

    Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string queue,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged);

    Task<long> TransferDlqMessages(ServiceBusConnectionString connectionString, string queue);
}
