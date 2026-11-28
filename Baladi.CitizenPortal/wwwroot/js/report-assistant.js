(function () {
    const description = document.getElementById('Description');
    const category = document.getElementById('Category');
    const suggestButton = document.getElementById('btn-suggest-ai');
    const panel = document.getElementById('ai-suggestion-panel');
    const suggestedDepartment = document.getElementById('SuggestedDepartment');

    if (!description || !suggestButton || !panel) return;

    suggestButton.addEventListener('click', async function () {
        suggestButton.disabled = true;
        panel.classList.add('d-none');
        try {
            const response = await fetch('/api/complaint-assistant/suggest', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': document.querySelector('input[name="__RequestVerificationToken"]')?.value || ''
                },
                body: JSON.stringify({
                    description: description.value || '',
                    category: category.value || null
                })
            });
            if (!response.ok) throw new Error('Suggestion failed');
            const data = await response.json();
            document.getElementById('ai-suggested-category').textContent = data.suggestedCategory;
            document.getElementById('ai-suggested-department').textContent = data.suggestedDepartment;
            document.getElementById('ai-summary').textContent = data.summary;
            document.getElementById('ai-confidence').textContent = data.confidenceNote || (data.usedAi ? 'AI suggestion' : 'Rule-based suggestion');
            if (suggestedDepartment) suggestedDepartment.value = data.suggestedDepartment;
            if (category && data.suggestedCategory) category.value = data.suggestedCategory;
            panel.classList.remove('d-none');
        } catch {
            panel.classList.remove('d-none');
            document.getElementById('ai-confidence').textContent = 'Could not load suggestions. Continue manually.';
        } finally {
            suggestButton.disabled = false;
        }
    });
})();