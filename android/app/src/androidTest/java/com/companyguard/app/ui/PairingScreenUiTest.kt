package com.companyguard.app.ui

import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.junit4.createAndroidComposeRule
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performTextInput
import com.companyguard.app.MainActivity
import org.junit.Rule
import org.junit.Test

/**
 * UI smoke tests for the pairing (first-run) screen.
 *
 * On a fresh install no persistent session exists, so [MainActivity] starts on the
 * "pairing" destination. These tests exercise only the local UI: display, input
 * validation and the loading/error presentation. They do not perform a real backend
 * redemption (that requires a configured HTTPS endpoint and a valid pairing code).
 */
class PairingScreenUiTest {

    @get:Rule
    val composeRule = createAndroidComposeRule<MainActivity>()

    @Test
    fun pairingScreen_displaysTitleAndInput() {
        composeRule.onNodeWithText("Connexion du téléphone").assertIsDisplayed()
        composeRule.onNodeWithText("Clé de connexion").assertIsDisplayed()
        composeRule.onNodeWithText("Connecter mon téléphone").assertIsDisplayed()
    }

    @Test
    fun pairingScreen_buttonDisabledWhenCodeBlank() {
        composeRule.onNodeWithText("Connecter mon téléphone").assertIsNotEnabled()
    }

    @Test
    fun pairingScreen_buttonEnabledAfterTypingCode() {
        composeRule.onNodeWithText("Clé de connexion").performTextInput("ABC-123")
        composeRule.onNodeWithText("Connecter mon téléphone").assertIsEnabled()
    }
}
