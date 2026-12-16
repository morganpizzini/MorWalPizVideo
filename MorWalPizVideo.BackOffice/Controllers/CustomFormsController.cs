using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MorWalPizVideo.BackOffice.Authorization;
using MorWalPizVideo.Models.Constraints;
using MorWalPiz.Contracts;
using MorWalPiz.Contracts.Contracts;
using MorWalPizVideo.MvcHelpers.Utils;
using MorWalPizVideo.Server.Models;
using MorWalPizVideo.Server.Services;
using MorWalPizVideo.BackOffice.Services;
using System.ComponentModel.DataAnnotations;

namespace MorWalPizVideo.BackOffice.Controllers
{
    public class CreateCustomFormRequest
    {
        [Required]
        public string Title { get; set; } = string.Empty;

        [Required]
        public string Description { get; set; } = string.Empty;

        [Required]
        public string Url { get; set; } = string.Empty;

        public CustomFormQuestion[] Questions { get; set; } = [];

        public bool Active { get; set; } = true;
        public CustomFormLifecycle? Lifecycle { get; set; }
        public CustomFormAccessMode? AccessMode { get; set; }
    }

    public class UpdateCustomFormRequest
    {
        [Required]
        public string Title { get; set; } = string.Empty;

        [Required]
        public string Description { get; set; } = string.Empty;

        [Required]
        public string Url { get; set; } = string.Empty;

        public CustomFormQuestion[] Questions { get; set; } = [];

        public bool Active { get; set; } = true;
        public CustomFormLifecycle? Lifecycle { get; set; }
        public CustomFormAccessMode? AccessMode { get; set; }
    }

    public class SubmitFormResponseRequest
    {
        [Required]
        public CustomFormAnswer[] Answers { get; set; } = [];
    }

    [RequireChannelScope]
    public class CustomFormsController : ApplicationControllerBase
    {
        private readonly IFormsService _formsService;
        private readonly ILogger<CustomFormsController> _logger;
        private readonly ICrossApiService _crossApiService;

        public CustomFormsController(
            IFormsService formsService,
            ILogger<CustomFormsController> logger,
            ICrossApiService crossApiService)
        {
            _formsService = formsService;
            _logger = logger;
            _crossApiService = crossApiService;
        }

        /// <summary>
        /// Get all custom forms
        /// </summary>
        [HttpGet]
        [AllowUser(AuthorizationPermissionKeys.FormsView, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult<IList<CustomFormContract>>> Fetch()
        {
            try
            {
                var channelId = HttpContext.GetChannelContext().ChannelId;
                var forms = await _formsService.GetAllFormsAsync(channelId);
                var contracts = new List<CustomFormContract>(forms.Count);
                foreach (var form in forms)
                {
                    contracts.Add(ContractUtils.Convert(form, await _formsService.GetResponseCountAsync(form.Id, channelId)));
                }

                return Ok(contracts);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching custom forms");
                return StatusCode(500, "An error occurred while fetching custom forms");
            }
        }

        /// <summary>
        /// Get custom form by ID
        /// </summary>
        [HttpGet("{id}")]
        [AllowUser(AuthorizationPermissionKeys.FormsView, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult<CustomFormContract>> GetById([FromRoute] string id)
        {
            try
            {
                var channelId = HttpContext.GetChannelContext().ChannelId;
                var form = await _formsService.GetFormByIdAsync(id, channelId);
                if (form == null)
                {
                    return NotFound($"Custom form with ID '{id}' not found");
                }

                return Ok(ContractUtils.Convert(form, await _formsService.GetResponseCountAsync(form.Id, channelId)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching custom form by ID: {Id}", id);
                return StatusCode(500, "An error occurred while fetching the custom form");
            }
        }

        /// <summary>
        /// Create a new custom form
        /// </summary>
        [HttpPost]
        [AllowUser(AuthorizationPermissionKeys.FormsCreate, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult<CustomFormContract>> Create([FromBody] CreateCustomFormRequest request)
        {
            try
            {
                // Validate questions
                if (request.Questions.Length == 0)
                {
                    return BadRequest("At least one question is required");
                }

                // Validate each question
                foreach (var question in request.Questions)
                {
                    if (string.IsNullOrWhiteSpace(question.QuestionText))
                    {
                        return BadRequest("Question text cannot be empty");
                    }

                    // Validate choice questions have options
                    if (question is MultipleChoiceQuestion mcq)
                    {
                        if (mcq.Options.Length == 0)
                        {
                            return BadRequest($"Multiple choice question '{question.QuestionText}' must have at least one option");
                        }
                    }
                    else if (question is SingleChoiceQuestion scq)
                    {
                        if (scq.Options.Length == 0)
                        {
                            return BadRequest($"Single choice question '{question.QuestionText}' must have at least one option");
                        }
                    }
                }

                var channelId = HttpContext.GetChannelContext().ChannelId;
                var form = new CustomForm(
                    request.Title,
                    request.Description,
                    request.Url,
                    request.Questions,
                    request.Active,
                    channelId: channelId,
                    lifecycle: request.Lifecycle,
                    accessMode: request.AccessMode
                );

                if (!await _formsService.SaveFormAsync(form, channelId))
                    return Conflict("A custom form with this URL already exists for the selected channel.");

                _logger.LogInformation("Custom form created: {Id} - {Title}", form.Id, form.Title);
                await InvalidatePublicFormCachesAsync();

                return CreatedAtAction(nameof(GetById), new { id = form.Id }, ContractUtils.Convert(form, 0));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating custom form");
                return StatusCode(500, "An error occurred while creating the custom form");
            }
        }

        /// <summary>
        /// Update an existing custom form
        /// </summary>
        [HttpPut("{id}")]
        [AllowUser(AuthorizationPermissionKeys.FormsUpdate, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult> Update(BaseRequestId<UpdateCustomFormRequest> request)
        {
            try
            {
                // Check if form exists
                var channelId = HttpContext.GetChannelContext().ChannelId;
                var existingForm = await _formsService.GetFormByIdAsync(request.Id, channelId);
                if (existingForm == null)
                {
                    return NotFound($"Custom form with ID '{request.Id}' not found");
                }

                // Validate questions
                if (request.Body.Questions.Length == 0)
                {
                    return BadRequest("At least one question is required");
                }

                // Validate each question
                foreach (var question in request.Body.Questions)
                {
                    if (string.IsNullOrWhiteSpace(question.QuestionText))
                    {
                        return BadRequest("Question text cannot be empty");
                    }

                    // Validate choice questions have options
                    if (question is MultipleChoiceQuestion mcq)
                    {
                        if (mcq.Options.Length == 0)
                        {
                            return BadRequest($"Multiple choice question '{question.QuestionText}' must have at least one option");
                        }
                    }
                    else if (question is SingleChoiceQuestion scq)
                    {
                        if (scq.Options.Length == 0)
                        {
                            return BadRequest($"Single choice question '{question.QuestionText}' must have at least one option");
                        }
                    }
                }

                var updatedForm = existingForm with
                {
                    Title = request.Body.Title,
                    Description = request.Body.Description,
                    Url = request.Body.Url,
                    Questions = request.Body.Questions,
                    Active = request.Body.Active,
                    Lifecycle = request.Body.Lifecycle,
                    AccessMode = request.Body.AccessMode
                };

                if (!await _formsService.UpdateFormAsync(updatedForm, channelId))
                    return Conflict("A custom form with this URL already exists for the selected channel.");

                _logger.LogInformation("Custom form updated: {Id} - {Title}", request.Id, updatedForm.Title);
                await InvalidatePublicFormCachesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating custom form with ID: {Id}", request.Id);
                return StatusCode(500, "An error occurred while updating the custom form");
            }
        }

        /// <summary>
        /// Delete a custom form
        /// </summary>
        [HttpDelete("{id}")]
        [AllowUser(AuthorizationPermissionKeys.FormsDelete, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult> Delete(BaseRequestId request)
        {
            try
            {
                // Check if form exists
                var channelId = HttpContext.GetChannelContext().ChannelId;
                var existingForm = await _formsService.GetFormByIdAsync(request.Id, channelId);
                if (existingForm == null)
                {
                    return NotFound($"Custom form with ID '{request.Id}' not found");
                }

                if (!await _formsService.DeleteFormAsync(request.Id, channelId))
                {
                    return Conflict("The custom form is referenced by a survey or has already been deleted.");
                }

                _logger.LogInformation("Custom form deleted: {Id}", request.Id);
                await InvalidatePublicFormCachesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting custom form with ID: {Id}", request.Id);
                return StatusCode(500, "An error occurred while deleting the custom form");
            }
        }

        private async Task InvalidatePublicFormCachesAsync()
        {
            await _crossApiService.ResetCache(CacheKeys.CustomForms);
            await _crossApiService.PurgeCache(CacheKeys.CustomForms);
            await _crossApiService.ResetCache(CacheKeys.Surveys);
            await _crossApiService.PurgeCache(CacheKeys.Surveys);
        }

        /// <summary>
        /// Submit a response to a form (anonymous)
        /// </summary>
        [AllowAnonymous]
        [HttpPost("{id}/responses")]
        public async Task<ActionResult> SubmitResponse(string id, [FromBody] SubmitFormResponseRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    return BadRequest("Form ID cannot be empty");
                }

                // Check if form exists
                var channelId = HttpContext.GetChannelContext().ChannelId;
                var form = await _formsService.GetFormByIdAsync(id, channelId);
                if (form == null)
                {
                    return NotFound($"Custom form with ID '{id}' not found");
                }

                // Check if form is active
                if (!form.Active)
                {
                    return BadRequest("This form is not currently accepting responses");
                }

                // Validate answers match questions
                if (request.Answers.Length != form.Questions.Length)
                {
                    return BadRequest("Number of answers must match number of questions");
                }

                // Validate each answer matches its question type
                for (int i = 0; i < form.Questions.Length; i++)
                {
                    var question = form.Questions[i];
                    var answer = request.Answers[i];

                    if (answer.QuestionId != question.QuestionId)
                    {
                        return BadRequest($"Answer question ID mismatch at position {i}");
                    }

                    // Validate answer type matches question type
                    if ((question is OpenQuestion or TextInputQuestion or NumberQuestion) && answer is not OpenAnswer)
                    {
                        return BadRequest($"Question '{question.QuestionText}' expects an open text answer");
                    }
                    else if (question is MultipleChoiceQuestion && answer is not MultipleChoiceAnswer)
                    {
                        return BadRequest($"Question '{question.QuestionText}' expects a multiple choice answer");
                    }
                    else if (question is SingleChoiceQuestion && answer is not SingleChoiceAnswer)
                    {
                        return BadRequest($"Question '{question.QuestionText}' expects a single choice answer");
                    }
                    else if (question is BooleanQuestion && answer is not BooleanAnswer)
                    {
                        return BadRequest($"Question '{question.QuestionText}' expects a true/false answer");
                    }

                    if (question is NumberQuestion && answer is OpenAnswer number &&
                        !string.IsNullOrWhiteSpace(number.TextResponse) &&
                        !NumberQuestionValidation.IsValid(number.TextResponse))
                    {
                        return BadRequest($"Question '{question.QuestionText}' expects a valid number");
                    }

                    // Validate required questions are answered
                    if (question.IsRequired)
                    {
                        if (answer is OpenAnswer oa && string.IsNullOrWhiteSpace(oa.TextResponse))
                        {
                            return BadRequest($"Question '{question.QuestionText}' is required");
                        }
                        else if (answer is MultipleChoiceAnswer mca && mca.SelectedOptionIds.Length == 0)
                        {
                            return BadRequest($"Question '{question.QuestionText}' is required");
                        }
                        else if (answer is SingleChoiceAnswer sca && string.IsNullOrWhiteSpace(sca.SelectedOptionId))
                        {
                            return BadRequest($"Question '{question.QuestionText}' is required");
                        }
                    }
                }

                var response = new CustomFormResponse(
                    Guid.NewGuid().ToString(),
                    DateTime.UtcNow,
                    request.Answers
                );

                await _formsService.AddResponseAsync(id, response, channelId);

                _logger.LogInformation("Form response submitted for form: {FormId}", id);

                return Ok(new { message = "Response submitted successfully", responseId = response.ResponseId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting form response for form ID: {Id}", id);
                return StatusCode(500, "An error occurred while submitting the response");
            }
        }

        /// <summary>
        /// Get all responses for a form
        /// </summary>
        [HttpGet("{id}/responses")]
        [AllowUser(AuthorizationPermissionKeys.FormsResponsesView, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult<CustomFormResponse[]>> GetResponses(string id)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    return BadRequest("Form ID cannot be empty");
                }

                var channelId = HttpContext.GetChannelContext().ChannelId;
                var form = await _formsService.GetFormByIdAsync(id, channelId);
                if (form == null)
                {
                    return NotFound($"Custom form with ID '{id}' not found");
                }

                var responses = await _formsService.GetResponsesAsync(id, channelId, 5000);
                return Ok(responses);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching responses for form ID: {Id}", id);
                return StatusCode(500, "An error occurred while fetching form responses");
            }
        }

        [HttpGet("{id}/responses/reconcile")]
        [AllowUser(AuthorizationPermissionKeys.FormsResponsesView, AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult<FormResponseCountReconciliation>> ReconcileResponses(string id)
        {
            var reconciliation = await _formsService.ReconcileCountsAsync(id, HttpContext.GetChannelContext().ChannelId);
            if (reconciliation == null)
            {
                return NotFound($"Custom form with ID '{id}' not found");
            }

            return Ok(reconciliation);
        }

        [HttpPost("responses/backfill")]
        [AllowUser(AuthorizationPermissionKeys.FormsManage)]
        public async Task<ActionResult<FormResponseBackfillBatchResult>> BackfillResponses([FromQuery] string? continuationToken = null, [FromQuery] int batchSize = 50)
        {
            var result = await _formsService.BackfillEmbeddedResponsesAsync(continuationToken, batchSize);
            return Ok(result);
        }
    }
}
