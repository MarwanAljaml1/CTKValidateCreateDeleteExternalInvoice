using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace CTKValidateCreateDeleteExternalInvoice
{
    public class ValidateExternalInvoice : IPlugin
    {
        private const string ExternalInvoiceEntity = "ctk_externalinvoices";
        private const string WorkOrderField = "ctk_workorder";

        private const string WorkOrderSubstatusField = "msdyn_substatus";
        private const string ValidationField = "ctk_bookingvalidation";
        private const string SubstatusNameField = "msdyn_name";

        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = factory.CreateOrganizationService(null);
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            try
            {
                if (!string.Equals(context.PrimaryEntityName, ExternalInvoiceEntity, StringComparison.OrdinalIgnoreCase))
                    return;

                if (!string.Equals(context.MessageName, "Create", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(context.MessageName, "Delete", StringComparison.OrdinalIgnoreCase))
                    return;

                Entity externalInvoice = GetExternalInvoiceData(context, service, tracing);
                if (externalInvoice == null)
                    return;

                EntityReference workOrderRef = externalInvoice.GetAttributeValue<EntityReference>(WorkOrderField);
                if (workOrderRef == null)
                    return;

                string substatusName;
                bool validationEnabled = IsValidationEnabled(service, workOrderRef, tracing, out substatusName);

                if (validationEnabled)
                {
                    string action = string.Equals(context.MessageName, "Delete", StringComparison.OrdinalIgnoreCase)
                        ? "delete"
                        : "create";

                    throw new InvalidPluginExecutionException(
                        $"You cannot {action} an External Invoice because the current Work Order Substatus is '{substatusName}'."
                    );
                }
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracing.Trace("ValidateExternalInvoice error: {0}", ex.ToString());
                throw new InvalidPluginExecutionException("An error occurred while validating the Work Order Substatus.");
            }
        }

        private static Entity GetExternalInvoiceData(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracing)
        {
            if (string.Equals(context.MessageName, "Create", StringComparison.OrdinalIgnoreCase))
            {
                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity target)
                {
                    return target;
                }

                return null;
            }

            if (string.Equals(context.MessageName, "Delete", StringComparison.OrdinalIgnoreCase))
            {
                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is EntityReference targetRef)
                {
                    tracing.Trace("Delete detected. Retrieving existing External Invoice.");

                    return service.Retrieve(
                        targetRef.LogicalName,
                        targetRef.Id,
                        new ColumnSet(WorkOrderField)
                    );
                }
            }

            return null;
        }

        private static bool IsValidationEnabled(
            IOrganizationService service,
            EntityReference workOrderRef,
            ITracingService tracing,
            out string substatusName)
        {
            substatusName = string.Empty;

            Entity workOrder = service.Retrieve(
                workOrderRef.LogicalName,
                workOrderRef.Id,
                new ColumnSet(WorkOrderSubstatusField)
            );

            EntityReference substatusRef = workOrder.GetAttributeValue<EntityReference>(WorkOrderSubstatusField);
            if (substatusRef == null)
            {
                tracing.Trace("Work Order has no Substatus.");
                return false;
            }

            Entity substatus = service.Retrieve(
                substatusRef.LogicalName,
                substatusRef.Id,
                new ColumnSet(ValidationField, SubstatusNameField)
            );

            substatusName = substatus.GetAttributeValue<string>(SubstatusNameField) ?? string.Empty;

            bool validationEnabled = substatus.GetAttributeValue<bool?>(ValidationField) ?? false;

            tracing.Trace("Substatus Name: {0}", substatusName);
            tracing.Trace("Validation Field ({0}): {1}", ValidationField, validationEnabled);

            return validationEnabled;
        }
    }
}